using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Saves the Engine's model into the SAP2000 model file it was opened from, without SAP2000 (Ahmed 2026-12-05: SAP2000
/// gets the same end state as ETABS, PR 513's <see cref="EdbSave"/>). The file's tables as the Engine read them and the
/// Engine's model written as that file's tables are compared row by row, in SAP2000's own names; each difference becomes
/// the SAP2000 writer's own edit (<see cref="SdbEdits"/>), applied to the file's records. The written file is then read
/// back, and its tables must be the Engine's, row for row: anything the writer does not make, or a read-back that differs,
/// is named and nothing is written, so the caller falls back to the text file (.s2k) route.
/// </summary>
public static partial class SdbSave
{
    /// <summary><paramref name="Saved"/> is the written file's model, read back: what the Engine holds from then on (what
    /// SAP2000 adds of itself with a change, such as the load case of a new pattern, is in it).</summary>
    public sealed record Result(bool Written, IReadOnlyList<string> Edits, IReadOnlyList<string> Refused, StructuralModel? Saved = null)
    {
        /// <summary>The changes written as the nearest SAP2000 save has them, no save showing their own (SdbEdits.Unproven).</summary>
        public IReadOnlyList<string> NotProven { get; init; } = [];

        /// <summary>Design settings SAP2000's file has no known place for: the caller keeps them beside it (SapKept).</summary>
        public IReadOnlyList<SapKept.Item> Kept { get; init; } = [];
    }

    /// <summary>The file's model, read without the program, as the Engine opens it.</summary>
    public static StructuralModel Open(string path) => Open(ProgramFile.Read(path), Path.GetFileNameWithoutExtension(path));

    static StructuralModel Open(ProgramFile file, string title, IReadOnlyList<SapKept.Item>? beside = null)
    {
        var model = SdbModel.Read(file, title, beside);
        model.Target = "sap2000";
        return model;
    }

    /// <summary>The tables of a model as the Engine writes them (a model opened from a SAP2000 file is that file, with
    /// only its changes put in).</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> Tables(StructuralModel m)
    {
        var t = CsiTableText.Parse(S2kWriter.Write(m).Text);
        if (t.TryGetValue("CONNECTIVITY - AREA", out var areas)) t["CONNECTIVITY - AREA"] = S2kReader.WholeAreas(areas);
        // The width of one of two angles or channels goes by t2 and dis; the file has no place of its own for it.
        foreach (var r in t.GetValueOrDefault("FRAME SECTION PROPERTIES 01 - GENERAL") ?? []) { r.Remove("SngAngWid"); r.Remove("SngChnWid"); }
        return t;
    }

    /// <summary>Writes <paramref name="target"/> into a copy of <paramref name="source"/> at <paramref name="output"/>
    /// (which may be the source itself). Nothing is written unless every difference is one the writer makes and the file
    /// read back gives the target's tables. <paramref name="shapes"/>: another file SAP2000 26.3 saved, where a record
    /// the source has none of is copied from (a new model saved into SAP2000's own generic file once that file's own
    /// objects are deleted: the file before the delete, Ehab 2026-12-07).</summary>
    public static Result Save(string source, StructuralModel target, string output, byte[]? shapes = null)
    {
        var file = ProgramFile.Read(source);
        var opened = Open(file, Path.GetFileNameWithoutExtension(source));
        var r = Save(file, opened, Tables(opened), source, target, output, shapes);
        if (shapes is null && BlankFiles.Firsts(source, r.Refused) is { } firsts) r = Save(source, target, output, firsts) is { Refused.Count: 0 } again ? again : r;
        return r;
    }

    /// <summary>The same from the file read and its tables, for many saves of one file (the single changes test).</summary>
    static Result Save(ProgramFile file, StructuralModel opened, Dictionary<string, List<Dictionary<string, string>>> was, string source, StructuralModel target, string output, byte[]? shapes)
    {
        if (SaveRenamed(file, opened, source, target, output, shapes) is { } renamed) return renamed; // SdbSave.DefinitionNames.cs
        var now = Tables(target);
        if (HingeDefaults(was, now, target)) now = Tables(target);
        now = NumbersOfGoneObjects(was, now);
        DrawnRows(opened, was, null);
        var drawings = DrawnRows(target, now, was);
        var relabels = Relabelled(ref was, now);
        RenamedMaterial(was, now);
        NoStoryGroups(was, now, target);
        // A joint with every restraint taken off has no row in SAP2000's table (P01's joint 92, 2026-12-23).
        if (now.TryGetValue("JOINT RESTRAINT ASSIGNMENTS", out var restraints))
            restraints.RemoveAll(r => new[] { "U1", "U2", "U3", "R1", "R2", "R3" }.All(k => S(r, k).Equals("No", StringComparison.OrdinalIgnoreCase)));
        FollowedValues(was, now);
        RowsPerTemperature(was, now);
        KeepObjectJoints(was, now);
        OneRowPerJoint(now);
        ConcreteRebar(opened, target, now);
        OffsetsWithLength(was, now);
        NoOrphanCompanions(now);
        CurvedFramesNoDesignRows(now);
        NoneFramesNoDesign(now);
        NoGoneDiaphragms(was, now);
        NoGoneMonitors(was, now);
        NoEdgeOnOlderSolids(file, was, now);
        var codes = CodeLoads(target, was, now);
        codes.AddRange(Resized(was, now));
        foreach (var why in UnwrittenRebar(opened, target, now)) codes.Add((why, null, why));
        codes.AddRange(drawings);
        var foundations = target.DefinitionTables?.GetValueOrDefault(SapFoundations.PropertyTable);
        if (foundations is not null) codes.AddRange(FoundationSteps(SapFoundations.Properties(opened), foundations,
            was.GetValueOrDefault("MATERIAL PROPERTIES 01 - GENERAL") is { Count: > 1 } mats ? mats[1].GetValueOrDefault("Material") : null));
        codes.AddRange(AssemblySteps(SapFoundationAssemblies.Of(opened), SapFoundationAssemblies.Of(target)));
        return Save(file, Path.GetFileNameWithoutExtension(source), was, now, output, codes, shapes, foundations,
            target.LoadPatterns.Where(p => p.Auto is not null).Select(p => p.Name).ToHashSet(StringComparer.Ordinal), relabels, SapFoundationAssemblies.Of(target));
    }

    /// <summary>A frame or area drawn after one of the file's was deleted can have that one's number, as SAP2000 numbers it too. It is another object (it has
    /// not the GUID the file's has), and read as the old one changed the save was refused; so it gets the next number that neither the file nor the model
    /// has, and the old one is deleted (2027-01-02).</summary>
    static Dictionary<string, List<Dictionary<string, string>>> NumbersOfGoneObjects(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        foreach (var (kind, table, key) in new[] { ("frame", "CONNECTIVITY - FRAME", "Frame"), ("area", "CONNECTIVITY - AREA", "Area") })
        {
            var (a, b) = (Listed(was, table, key), Listed(now, table, key));
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            var used = a.Keys.Concat(b.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (kind == "frame") // cables and tendons are counted with the frames
                foreach (var (other, column) in new[] { ("CONNECTIVITY - CABLE", "Cable"), ("CONNECTIVITY - TENDON", "Tendon") })
                    used.UnionWith(Listed(was, other, column).Keys.Concat(Listed(now, other, column).Keys));
            var next = 1;
            foreach (var (name, row) in b)
                if (S(row, "GUID").Length == 0 && name.All(char.IsAsciiDigit) && a.TryGetValue(name, out var old) && S(old, "GUID").Length > 0)
                {
                    while (!used.Add(next.ToString(CultureInfo.InvariantCulture))) next++;
                    names[name] = next.ToString(CultureInfo.InvariantCulture);
                }
            if (names.Count > 0) now = WithNames(now, kind, names);
        }
        return now;
    }

    /// <summary>The joints, frames, areas and solids given new names (Edit > Change Labels), as the first steps of the save, and the file's
    /// tables with those names: every later step looks an object up by its new name.</summary>
    static List<(string What, Action<SdbEdits> Step)> Relabelled(ref Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var steps = new List<(string, Action<SdbEdits>)>();
        foreach (var (kind, table, key, list) in NamedInPlace)
        {
            if (kind is not ("joint" or "frame" or "area" or "solid")) continue;
            var names = GivenNames(was, now, table, key);
            if (names.Count == 0) continue;
            was = WithNames(was, kind, names);
            steps.Add(names.Count == 1 ? names.Select(n => ($"rename {kind} {n.Key} to {n.Value}", (Action<SdbEdits>)(e => e.RenameInPlace(kind, list, n.Key, n.Value)))).First()
                : ($"give {names.Count} {kind}s new names", e => e.RenameAllInPlace(kind, list, names)));
        }
        return steps;
    }

    /// <summary>Define > Foundation Properties: SAP2000's text file has no rows of them, so the Engine's own table is
    /// compared with the file's records (SdbEdits.Foundations): a property the Engine no longer has is deleted, a new one
    /// added; one changed is refused, as no SAP2000 26.3 save shows a property changed (part 3 only adds them).</summary>
    internal static List<(string What, Action<SdbEdits>? Step, string? Refusal)> FoundationSteps(List<Dictionary<string, string>> file, List<Dictionary<string, string>> engine, string? secondMaterial = null)
    {
        var steps = new List<(string, Action<SdbEdits>?, string?)>();
        static string Name(Dictionary<string, string> r) => r.GetValueOrDefault("Name") ?? "";
        foreach (var r in file.Where(r => !engine.Exists(e => Name(e) == Name(r))))
        {
            var name = Name(r);
            steps.Add(($"delete foundation property {name}", e => e.DeleteFoundationProperty(name), null));
        }
        foreach (var r in engine)
        {
            var name = Name(r);
            var what = $"foundation property {name}";
            if (file.Find(f => Name(f) == name) is { } had)
            {
                if (!SdbEdits.SameFoundation(had, r)) steps.Add((what, null, $"changing {what}: no SAP2000 26.3 save shows a foundation property changed (sap2000-objects part 3 only adds them); delete it and add it again"));
                continue;
            }
            if (SdbEdits.FoundationRefusal(r, secondMaterial) is { } why) { steps.Add((what, null, why)); continue; }
            var row = new Dictionary<string, string>(r, StringComparer.Ordinal);
            steps.Add(($"add {what} ({r.GetValueOrDefault("Type")})", e => e.AddFoundationProperty(row), null));
        }
        return steps;
    }

    /// <summary>SAP2000 26.3 puts an edge constraint on every solid it extrudes, and so does the Engine. An older version's solid has no place for one and its
    /// own extrude gives none, so a new solid in its file goes in without (2027-01-02). One the engineer puts on a solid the file has is still named.</summary>
    static void NoEdgeOnOlderSolids(ProgramFile file, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        if (now.GetValueOrDefault("SOLID EDGE CONSTRAINT ASSIGNMENTS") is not { Count: > 0 } edges) return;
        var version = ProgramModel.ReadOnly(file).Version;
        if (!SapOlderRecords.Is(file.Program, version) || SapOlderRecords.FormatOf("S_SOLIDOBJECTS", version) is null or >= 3) return;
        var had = (was.GetValueOrDefault("CONNECTIVITY - SOLID") ?? []).Select(r => S(r, "Solid")).ToHashSet(StringComparer.Ordinal);
        edges.RemoveAll(r => !had.Contains(S(r, "Solid")));
    }

    /// <summary>Define > Foundation Assemblies: the footings drawn, compared with the file's records as the properties are. One with the same
    /// objects and another name was renamed; one gone was unlinked, or went with its objects; a new one was drawn.</summary>
    internal static List<(string What, Action<SdbEdits>? Step, string? Refusal)> AssemblySteps(List<Dictionary<string, string>> file, List<Dictionary<string, string>> engine)
    {
        var steps = new List<(string, Action<SdbEdits>?, string?)>();
        var left = engine.ToList();
        foreach (var had in file)
        {
            var name = had["Name"];
            if (left.Find(r => r["Name"] == name && SameAssembly(had, r)) is { } same) { left.Remove(same); continue; }
            if (left.Find(r => !file.Exists(f => f["Name"] == r["Name"]) && SameAssembly(had, r)) is { } renamed)
            {
                left.Remove(renamed);
                var to = renamed["Name"];
                steps.Add(($"rename foundation assembly {name} to {to}", e => e.RenameFoundation(name, to), null));
            }
            else steps.Add(($"foundation assembly {name} unlinked", e => e.UnlinkFoundation(name), null));
        }
        foreach (var r in left)
        {
            var row = new Dictionary<string, string>(r, StringComparer.Ordinal);
            steps.Add(($"add foundation assembly {row["Name"]} ({row["Property"]})", e => e.AddFoundationAssembly(row), null));
        }
        return steps;
    }

    /// <summary>The same property, angle and shells: joints and frames may have been given other names, or one of them deleted.</summary>
    static bool SameAssembly(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.GetValueOrDefault("Property") == b.GetValueOrDefault("Property") && Value(a.GetValueOrDefault("Rotation") ?? "0") == Value(b.GetValueOrDefault("Rotation") ?? "0") && a.GetValueOrDefault("Areas") == b.GetValueOrDefault("Areas") && a.GetValueOrDefault("Links") == b.GetValueOrDefault("Links");

    /// <summary>A case whose monitored joint is deleted watches none: the delete itself takes it out of the case (13-new, 2026-12-31), so it is no edit of its own.</summary>
    static void NoGoneMonitors(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, Dictionary<string, List<Dictionary<string, string>>>? also = null)
    {
        static HashSet<string> Joints(Dictionary<string, List<Dictionary<string, string>>> t) => (t.GetValueOrDefault("JOINT COORDINATES") ?? []).Select(r => S(r, "Joint")).ToHashSet(StringComparer.Ordinal);
        var gone = Joints(was);
        gone.ExceptWith(Joints(now));
        if (gone.Count == 0) return;
        foreach (var r in was.Concat(now).Concat(also ?? []).Where(t => t.Key.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value))
            if (r.TryGetValue("MonitorJt", out var joint) && gone.Contains(joint)) r["MonitorJt"] = "";
    }

    /// <summary>A curved frame has no design procedure or load transfer row in SAP2000's export (11-extras CURVED1,
    /// sap-kinds-am V01 frame 1002): the rows the Engine kept from the file for a frame it made curved go, as SAP2000 drops them.</summary>
    public static void CurvedFramesNoDesignRows(Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var curved = (now.GetValueOrDefault("CONNECTIVITY - FRAME") ?? []).Where(r => Yes(r, "IsCurved")).Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
        if (curved.Count == 0) return;
        foreach (var t in new[] { "FRAME DESIGN PROCEDURES", "FRAME LOAD TRANSFER OPTIONS" })
            now.GetValueOrDefault(t)?.RemoveAll(r => curved.Contains(S(r, "Frame")));
    }

    public static long? ShapeCode(string shape) => shape switch { "I/Wide Flange" => 1, "Channel" => 2, "Tee" => 3, "Angle" => 4, "Double Angle" => 5, "Box/Tube" => 6, "Pipe" => 7, "General" => 10, "Double Channel" => 11, _ => ColdFormedCodes.TryGetValue(shape, out var cold) ? cold : null };

    /// <summary>The record fields of a new I, tube, pipe or General section from its row (SdbEdits.AddShapedSection): the
    /// steel shapes' properties worked out from their sizes, a General's taken as the row gives them. Null when the sizes
    /// are not all there, or fillets do not fit between the flanges.</summary>
    public static Dictionary<string, double>? ShapedFields(long code, Dictionary<string, string> r)
    {
        if (ColdFormedCodes.FirstOrDefault(x => x.Value == code).Key is { } cold) return ColdFormedFields(cold, r);
        double V(string k) => r.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
        var f = new Dictionary<string, double>(StringComparer.Ordinal);
        if (code == 10)
        {
            foreach (var (k, field) in new[] { ("t3", "T3"), ("t2", "T2"), ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("AS2", "As2"), ("AS3", "As3"),
                ("S33Top", "S33Top"), ("S33Bot", "S33Bot"), ("S22Left", "S22Left"), ("S22Right", "S22Right"), ("Z33", "Z33"), ("Z22", "Z22"), ("R33", "R33"), ("R22", "R22"), ("Cw", "Cw"),
                ("I23", "47"), ("CGOffset3", "22"), ("CGOffset2", "23"), ("EccV2", "24"), ("EccV3", "25") })
                f[field] = V(k);
            return f["Area"] > 0 ? f : null;
        }
        // A steel I with fillets: SAP2000's chorded outline and the outline's shear areas (SdbSave.FilletI.cs). Field 18 is the
        // fillet radius, 48 and 49 the principal moments (P22g's records).
        if (V("FilletRadius") > 0)
        {
            double fd = V("t3"), fb = V("t2"), ftf = V("tf"), ftw = V("tw"), fr = V("FilletRadius"), fbb = V("t2b") > 0 ? V("t2b") : fb, ftfb = V("tfb") > 0 ? V("tfb") : ftf;
            if (code is 2 or 3 or 4 or 6) return FilletShapeFields(code, r, fd, fb, ftf, ftw, fr); // SdbSave.FilletShapes.cs
            if (code is 5 or 11) return null; // two angles or channels with fillets: no save of SAP2000's shows their values
            if (code != 1 || SapFilletI(fd, fb, ftf, ftw, fbb, ftfb, fr) is not { } fv) return null;
            f["T3"] = fd; f["T2"] = fb; f["Tf"] = ftf; f["Tw"] = ftw; f["T2b"] = fbb; f["Tfb"] = ftfb; f["18"] = fr;
            foreach (var (k, v) in fv) f[k] = v;
            f["48"] = Math.Max(fv["I33"], fv["I22"]); f["49"] = Math.Min(fv["I33"], fv["I22"]);
            return f;
        }
        double d = V("t3"), b = V("t2"), tf = V("tf"), tw = V("tw"), bb = V("t2b") > 0 ? V("t2b") : b, tfb = V("tfb") > 0 ? V("tfb") : tf;
        if (code is 2 or 3 or 4) return OpenShapeFields(code, d, b, tf, tw);
        if (code is 5 or 11) return DoubleShapeFields(code, d, b, tf, tw, V("dis"));
        var word = code switch { 1 => "I/Wide Flange", 6 => "Box/Tube", _ => "Pipe" };
        var dims = new Dictionary<string, double> { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw, ["BBOTTOM"] = bb, ["TFBOTTOM"] = tfb };
        if (CsiProMax.S2k.S2kWriter.PropsOf(word, dims) is not { } p) return null;
        f["T3"] = d;
        if (code != 7) { f["T2"] = b; f["Tf"] = tf; }
        else f["T2"] = d; // a pipe's width is its diameter in every one SAP2000 saved (eleven, 2026-12-23)
        f["Tw"] = tw;
        if (code == 1) { f["T2b"] = bb; f["Tfb"] = tfb; }
        var (top, bot, left, right) = (p.S33Top > 0 ? p.S33Top : p.S33, p.S33Bot > 0 ? p.S33Bot : p.S33, p.S22Left > 0 ? p.S22Left : p.S22, p.S22Right > 0 ? p.S22Right : p.S22);
        foreach (var (k, v) in new[] { ("Area", p.A), ("J", code == 1 ? SdbEdits.SapITorsion(d, b, tf, tw, bb, tfb) : p.J), ("I33", p.I33), ("I22", p.I22), ("As2", p.As2), ("As3", p.As3),
            ("S33Top", top), ("S33Bot", bot), ("S22Left", left), ("S22Right", right), ("Z33", p.Z33), ("Z22", p.Z22), ("R33", Math.Sqrt(p.I33 / p.A)), ("R22", Math.Sqrt(p.I22 / p.A)) })
            f[k] = v;
        // A doubly symmetric I's I22, Z22 and Z33 (and S22 from that I22) in SAP2000's own arithmetic (SdbEdits.SapSymmetricI).
        if (code == 1 && b == bb && tf == tfb) { var (i22, z22, z33) = SdbEdits.SapSymmetricI(d, b, tf, tw); f["I22"] = i22; f["Z22"] = z22; f["Z33"] = z33; f["S22Left"] = f["S22Right"] = i22 / (b / 2); f["R22"] = Math.Sqrt(i22 / p.A); }
        // A pipe's shear areas: I·2t / Q, Q the first moment of half the ring, (2/3)(ro³ - ri³) (the pile's five pipes, to 1 ulp).
        if (code == 7) { double ro = d / 2, ri = ro - tw; f["As2"] = f["As3"] = p.I33 * 2 * tw / (2.0 / 3 * (ro * ro * ro - ri * ri * ri)); }
        // An I's notional size: twice the area over 2 d + the two flange widths - 2 tw, as SAP2000 has it (C2g C2-STEEL, X12a's three, P01's FSEC1).
        if (code == 1) f["Notional"] = 2 * f["Area"] / (2 * d + b + bb - 2 * tw);
        // A tube's and a pipe's: twice the area over the outside and the inside perimeters together, so a pipe's is its wall (DA's
        // eight tubes; STEEL PIPE and its four sizes in P13, 2026-12-23).
        if (code == 6) f["Notional"] = 2 * f["Area"] / (4 * (d + b) - 4 * (tf + tw));
        if (code == 7) f["Notional"] = 2 * f["Area"] / (Math.PI * (2 * d - 2 * tw));
        // An I section's warping constant: h² (tf b³)(tfb bb³) / 12 (tf b³ + tfb bb³), h between the flanges' middles (FSEC1:
        // tf b³ h² / 24, SAP2000's 7.176e-8).
        if (code == 1) { double top3 = tf * b * b * b, bot3 = tfb * bb * bb * bb, h = d - (tf + tfb) / 2; f["Cw"] = h * h * top3 * bot3 / (12 * (top3 + bot3));
            // Flanges of two sizes: the centre of gravity from the depth's middle, the shear centre from it, and the centre's depth
            // from the top (SAP2000's save DA, DA-UI0 to DA-UI7, 2026-12-23).
            if (b != bb || tf != tfb) { var yc = p.I33 / p.S33Bot; f["23"] = yc - d / 2; f["25"] = tfb / 2 + h * top3 / (top3 + bot3) - yc; f["40"] = d - yc; }
        }
        return f;
    }

    /// <summary>A plastic modulus of bands one after another (each from, to, width) about the line that halves the area: SAP2000 26.3's own on
    /// its 37 channels, 36 angles and 34 tees of sap-sectprops.csv, P4, P5 and DA, to 15 digits (2026-12-23).</summary>
    static double PlasticModulus(params (double From, double To, double Width)[] bands)
    {
        double half = bands.Sum(x => (x.To - x.From) * x.Width) / 2, below = 0, at = bands[^1].To;
        foreach (var (from, to, width) in bands)
        {
            if (below + (to - from) * width >= half) { at = from + (half - below) / width; break; }
            below += (to - from) * width;
        }
        return bands.Sum(x => x.Width * (at > x.From && at < x.To ? ((at - x.From) * (at - x.From) + (x.To - at) * (x.To - at)) / 2 : (x.To - x.From) * Math.Abs((x.From + x.To) / 2 - at)));
    }

    /// <summary>An angle's torsion constant as SAP2000 26.3 makes it, also with legs of two thicknesses (Roark's L).</summary>
    public static double AngleTorsion(double d, double b, double tf, double tw) =>
        b * tf * tf * tf * (1.0 / 3 - 0.21 * tf / b) + (d - tf) * tw * tw * tw * (1.0 / 3 - 0.105 * tw / (d - tf)) + 0.07 * Math.Min(tf, tw) * Math.Pow(Math.Max(tf, tw), 3);

    /// <summary>A steel channel (2), tee (3) or angle (4) section's record fields, as SAP2000 26.3 saved CPM-CHN, CPM-TEE and
    /// CPM-ANG (P4, 2026-12-14). Area, I, S, Z, r, the shear areas (d tw; b tf, 2 b tf for a channel, 5/6 b tf for a tee),
    /// the centroid (fields 39, 40), centre of gravity offsets (22, 23), shear centre eccentricities (24, 25; a channel's
    /// also from the web's back, 62), an angle's I23 and principal values (47 to 49, 54) and the warping constant of the
    /// angle and tee and their torsion constants are SAP2000's own to the last digits (P4 and P5, unequal legs too); the
    /// plastic moduli are the exact ones of the plates (<see cref="PlasticModulus"/>). A channel's warping constant is SAP2000's own too (its API's 30 channels, 2026-12-14).
    /// An angle with legs of two thicknesses warps as one of their average thickness, area over the middle lines' length: the
    /// API's 30 such angles (pc-captures/tonight/sap-sectprops.csv) and DA's two, to the last digits (2026-12-23). "Notional" is twice the
    /// area over the outline (time-dependent row).</summary>
    static Dictionary<string, double>? OpenShapeFields(long code, double d, double b, double tf, double tw)
    {
        if (d <= 0 || b <= 0 || tf <= 0 || tw <= 0 || tw >= b || (code == 2 ? 2 * tf : tf) >= d) return null;
        var word = code switch { 2 => "Channel", 3 => "Tee", _ => "Angle" };
        var dims = new Dictionary<string, double> { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw };
        if (CsiProMax.S2k.S2kWriter.PropsOf("steel " + word.ToLowerInvariant(), dims) is not { } p) return null;
        var (z33, z22) = code switch
        {
            2 => (PlasticModulus((0, tf, b), (tf, d - tf, tw), (d - tf, d, b)), PlasticModulus((0, tw, d), (tw, b, 2 * tf))),
            3 => (PlasticModulus((0, d - tf, tw), (d - tf, d, b)), PlasticModulus((0, (b - tw) / 2, tf), ((b - tw) / 2, (b + tw) / 2, d), ((b + tw) / 2, b, tf))),
            _ => (PlasticModulus((0, tf, b), (tf, d, tw)), PlasticModulus((0, tw, d), (tw, b, tf))),
        };
        static double Plate(double l, double t, double k) => l * t * t * t * (1.0 / 3 - k * t / l);
        var f = new Dictionary<string, double>(StringComparer.Ordinal) { ["T3"] = d, ["T2"] = b, ["Tf"] = tf, ["Tw"] = tw };
        var (top, bot, left, right) = (p.S33Top > 0 ? p.S33Top : p.S33, p.S33Bot > 0 ? p.S33Bot : p.S33, p.S22Left > 0 ? p.S22Left : p.S22, p.S22Right > 0 ? p.S22Right : p.S22);
        foreach (var (k, v) in new[] { ("Area", p.A), ("I33", p.I33), ("I22", p.I22), ("S33Top", top), ("S33Bot", bot), ("S22Left", left), ("S22Right", right),
            ("Z33", z33), ("Z22", z22), ("R33", Math.Sqrt(p.I33 / p.A)), ("R22", Math.Sqrt(p.I22 / p.A)), ("As2", d * tw) })
            f[k] = v;
        if (code == 2)
        {
            // Web at the back (x 0 to tw, full depth), flanges top and bottom to the tips; x from the web's back.
            double af = (b - tw) * tf, a = d * tw + 2 * af, xb = (d * tw * tw / 2 + 2 * af * (tw + (b - tw) / 2)) / a;
            double b1 = b - tw / 2, h = d - tf, e = 3 * b1 * b1 * tf / (6 * b1 * tf + h * tw);
            f["J"] = 2 * Plate(b, tf, 0.21) + Plate(d - 2 * tf, tw, 0.21);
            f["As3"] = 2 * b * tf;
            f["22"] = b / 2 - xb; f["24"] = xb - tw / 2 + e; f["39"] = xb; f["62"] = e - tw / 2;
            // Warping: the flanges' sectorial area about the web's middle (tf h² b1³ / 6), moved to the thin-wall shear centre
            // e with the whole section's I33, not the thin-wall one: Cw = tf h² b1³/6 - 2 e Q + e² I33, Q = tf h² b1² / 4.
            // SAP2000 26.3's own to 2e-15 on the 30 channels of its API (sap-sectprops.csv, 2026-12-14); the textbook
            // thin-wall formula was 0.1 to 6% under.
            double q = tf * h * h * b1 * b1 / 4;
            f["Cw"] = tf * h * h * b1 * b1 * b1 / 6 - 2 * e * q + e * e * p.I33;
            f["Notional"] = 2 * a / (2 * d + 4 * b - 2 * tw);
        }
        else if (code == 3)
        {
            // Flange on top (full width), web below it; y from the top.
            double af = b * tf, aw = (d - tf) * tw, a = af + aw, yt = (af * tf / 2 + aw * (tf + (d - tf) / 2)) / a;
            double i1 = tf * b * b * b / 12, i2 = (d - tf) * tw * tw * tw / 12, ysc = (i1 * tf / 2 + i2 * (tf + (d - tf) / 2)) / (i1 + i2);
            // Roark's T: flange b tf³ (1/3 - 0.21 tf/b), stem (d - tf) tw³ (1/3 - 0.105 tw/(d - tf)), and 0.15 (tmin/tmax) tmax⁴ for the
            // joint (CPM-TEE, T2, T3 of P4/P5, and the 30 of SAP2000's API with DC-T1, whose web may be the thicker, 2026-12-23).
            f["J"] = Plate(b, tf, 0.21) + Plate(d - tf, tw, 0.105) + 0.15 * Math.Min(tf, tw) * Math.Pow(Math.Max(tf, tw), 3);
            f["As3"] = b * tf * 5 / 6;
            f["23"] = d / 2 - yt; f["25"] = yt - ysc; f["40"] = yt;
            f["Cw"] = Math.Pow(b * tf, 3) / 144 + Math.Pow((d - tf / 2) * tw, 3) / 36;
            f["Notional"] = 2 * a / (2 * b + 2 * d);
        }
        else
        {
            // Vertical leg (x 0 to tw, full depth) and horizontal leg (y 0 to tf, tw to b); x from the vertical leg's back, y
            // from the horizontal leg's underside. The shear centre: each leg's midline weighted by its stiffness across.
            double av = d * tw, ah = (b - tw) * tf, a = av + ah;
            double xb = (av * tw / 2 + ah * (tw + (b - tw) / 2)) / a, yb = (av * d / 2 + ah * tf / 2) / a;
            double lv = d - tf / 2, lh = b - tw / 2;
            double xsc = (tw * lv * lv * lv / 12 * tw / 2 + lh * tf * tf * tf / 12 * (tw / 2 + lh / 2)) / (tw * lv * lv * lv / 12 + lh * tf * tf * tf / 12);
            double ysc = (tf * lh * lh * lh / 12 * tf / 2 + lv * tw * tw * tw / 12 * (tf / 2 + lv / 2)) / (tf * lh * lh * lh / 12 + lv * tw * tw * tw / 12);
            var i23 = -(av * (tw / 2 - xb) * (d / 2 - yb) + ah * (tw + (b - tw) / 2 - xb) * (tf / 2 - yb));
            double mid = (p.I33 + p.I22) / 2, rad = Math.Sqrt(Math.Pow((p.I33 - p.I22) / 2, 2) + i23 * i23);
            var theta = 0.5 * Math.Atan2(-2 * i23, p.I33 - p.I22);
            if (theta < 0) theta += Math.PI;
            // Roark's L: horizontal leg b tf³ (1/3 - 0.21 tf/b), the rest of the vertical (d - tf) tw³ (1/3 - 0.105 tw/(d - tf)),
            // and 0.07 tmin tmax³ for the corner (CPM-ANG, L2; with two thicknesses the API's 30 angles, to the last digits).
            f["J"] = AngleTorsion(d, b, tf, tw);
            f["As3"] = b * tf;
            f["22"] = b / 2 - xb; f["23"] = yb - d / 2; f["24"] = xb - xsc; f["25"] = ysc - yb; f["39"] = xb; f["40"] = yb;
            f["47"] = i23; f["48"] = mid + rad; f["49"] = mid - rad; f["54"] = theta;
            f["Cw"] = tf == tw ? (Math.Pow(tf * (b - tw / 2), 3) + Math.Pow(tw * (d - tf / 2), 3)) / 36 : Math.Pow(a / (lv + lh), 3) * (lv * lv * lv + lh * lh * lh) / 36;
            f["Notional"] = 2 * a / (2 * b + 2 * d);
        }
        return f;
    }

    /// <summary>Two steel angles (5) or two channels (11) back to back with <paramref name="gap"/> between them, <paramref name="b"/> wide over all, the
    /// angles' flat legs on top: SAP2000 26.3's own double angle and double channel to the last digits (2026-12-31). Field 17 is the gap; 23, 25 and 40 are
    /// an angle pair's centre of gravity from the middle of its depth, its shear centre from that and its depth from the top. Its warping constant
    /// goes by the upright legs' thickness, as ETABS 23.2's pair of two thicknesses shows; SAP2000's pair had legs of one thickness. SAP2000 gives an angle pair no notional size.</summary>
    static Dictionary<string, double>? DoubleShapeFields(long code, double d, double b, double tf, double tw, double gap)
    {
        double w = (b - gap) / 2, c = b / 2;
        var channels = code == 11;
        if (!(d > 0 && tf > 0 && tw > 0 && gap >= 0 && tw < w && (channels ? 2 * tf : tf) < d)) return null;
        if (CsiProMax.S2k.S2kWriter.PropsOf(channels ? "steel double channel" : "steel double angle", new Dictionary<string, double> { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw, ["DIS"] = gap }) is not { } p) return null;
        static double Cube(double x) => x * x * x;
        var flats = channels ? 2 * tf : tf;
        var f = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["T3"] = d, ["T2"] = b, ["Tf"] = tf, ["Tw"] = tw, ["17"] = gap, ["Area"] = p.A, ["I33"] = p.I33, ["I22"] = p.I22, ["As2"] = 2 * d * tw, ["As3"] = 2 * w * flats,
            ["S33Top"] = p.S33Top, ["S33Bot"] = p.S33Bot, ["S22Left"] = p.I22 / c, ["S22Right"] = p.I22 / c, ["R33"] = Math.Sqrt(p.I33 / p.A), ["R22"] = Math.Sqrt(p.I22 / p.A),
            ["Z33"] = channels ? PlasticModulus((0, tf, 2 * w), (tf, d - tf, 2 * tw), (d - tf, d, 2 * w)) : PlasticModulus((0, tf, 2 * w), (tf, d, 2 * tw)),
            ["Z22"] = PlasticModulus((0, w - tw, flats), (w - tw, w, d), (w + gap, w + gap + tw, d), (w + gap + tw, b, flats)),
        };
        if (channels)
        {
            // Twice one channel's (OpenShapeFields), each about its own shear centre.
            if (OpenShapeFields(2, d, w, tf, tw) is not { } one) return null;
            (f["J"], f["Cw"], f["Notional"]) = (2 * one["J"], 2 * one["Cw"], one["Notional"]);
            return f;
        }
        var yc = p.I33 / p.S33Bot;
        f["J"] = 2 * AngleTorsion(d, w, tf, tw);
        f["Cw"] = Cube(tw) * (Cube(w - tw / 2) + Cube(d - tf / 2)) / 18;
        f["23"] = yc - d / 2; f["40"] = d - yc; f["25"] = d - yc - DoubleAngleShear(d, b, tf, tw);
        f["Notional"] = 0;
        return f;
    }

    /// <summary>How far a double angle's shear centre is below its top: its flat legs' middle and its upright legs', each by its stiffness across,
    /// as SAP2000 26.3 and ETABS 23.2 work it out (the one of each to the last digits, 2026-12-31).</summary>
    internal static double DoubleAngleShear(double d, double b, double tf, double tw)
    {
        double flat = tf * Math.Pow(b - tw / 2, 3) / 12, up = (d - tf / 2) * tw * tw * tw / 12;
        return tf / 2 + (d - tf / 2) / 2 * up / (flat + up);
    }

    /// <summary>A frame given SAP2000's None section has no design: SAP2000 sets its design procedure to No Design (P1
    /// 2026-12-14, frame 1011), so the row the Engine kept from the file says so too.</summary>
    public static void NoneFramesNoDesign(Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var undesigned = (now.GetValueOrDefault("FRAME DESIGN PROCEDURES") ?? []).Where(r => S(r, "DesignProc") == "No Design").Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
        if (undesigned.Count > 0)
            foreach (var overwrites in now.Where(kv => kv.Key.StartsWith("OVERWRITES - CONCRETE DESIGN - ", StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Value)) overwrites.RemoveAll(r => undesigned.Contains(S(r, "Frame")));
        var none = (now.GetValueOrDefault("FRAME SECTION ASSIGNMENTS") ?? []).Where(r => S(r, "AnalSect").Equals("None", StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
        if (none.Count == 0) return;
        foreach (var r in now.GetValueOrDefault("FRAME DESIGN PROCEDURES") ?? []) if (none.Contains(S(r, "Frame"))) r["DesignProc"] = "No Design";
    }

    /// <summary>SAP2000's rows that go with a section and nothing else (its time-dependent row), and the section's own table.</summary>
    static readonly (string Companion, string Key, string Owner, string OwnerKey)[] Companions =
    [
        ("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", "SectionName", "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName"),
        ("AREA SECTION PROPERTY - TIME DEPENDENT", "Section", "AREA SECTION PROPERTIES", "Section"),
    ];

    /// <summary>A companion row of a section the Engine no longer has goes with it: the Engine keeps the file's
    /// time-dependent rows as the file had them, so a section renamed after a save (CPM-B300 to CPM-B350) left its old
    /// row behind, and the read-back found it only in the Engine (0.4.113 SAP2000 report bug 5, Ehab 2026-12-07). SAP2000
    /// keeps the row with the section; the new name's row is SAP2000's own default, as for any new section.</summary>
    public static void NoOrphanCompanions(Dictionary<string, List<Dictionary<string, string>>> now)
    {
        foreach (var (companion, key, owner, ownerKey) in Companions)
        {
            if (!now.TryGetValue(companion, out var rows) || !now.TryGetValue(owner, out var owners)) continue;
            var have = owners.Select(r => S(r, ownerKey)).ToHashSet(StringComparer.Ordinal);
            rows.RemoveAll(r => !have.Contains(S(r, key)));
        }
    }

    static long EdbTendonKind(string type) => type.Trim().ToLowerInvariant() switch
    {
        "linear" => SdbEdits.TendonLinear, "parabola intermediate point" => SdbEdits.TendonParabolaMid, "parabola end point" => SdbEdits.TendonParabolaEnd,
        "circle intermediate point" => SdbEdits.TendonCircleMid, "circle end point" => SdbEdits.TendonCircleEnd, _ => 0,
    };

    /// <summary>A joint of the file that a solid, cable, tendon or link still uses stays: the Engine writes joints from its
    /// frames, areas and points, so when convert_areas_to_solids takes area 62 off the pile model its corner 138, now the
    /// two solids' middle joint, had no row and read as deleted (every-command test, 2026-12-06). SAP2000 keeps such a
    /// joint; the file's row is put back.</summary>
    internal static void KeepObjectJoints(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var rows = now.GetValueOrDefault("JOINT COORDINATES");
        if (rows is null) return;
        var have = rows.Select(r => S(r, "Joint")).ToHashSet(StringComparer.Ordinal);
        var filed = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var r in was.GetValueOrDefault("JOINT COORDINATES") ?? []) filed.TryAdd(S(r, "Joint"), r);
        foreach (var table in new[] { "CONNECTIVITY - SOLID", "CONNECTIVITY - CABLE", "CONNECTIVITY - TENDON", "CONNECTIVITY - LINK" })
            foreach (var r in now.GetValueOrDefault(table) ?? [])
                foreach (var (k, v) in r)
                    if (k.StartsWith("Joint", StringComparison.OrdinalIgnoreCase) && !have.Contains(v) && filed.TryGetValue(v, out var row))
                    {
                        rows.Add(new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase));
                        have.Add(v);
                    }
    }

    /// <summary>SAP2000 keeps a frame's end offsets as parts of its length, so a frame made longer by a joint moved keeps
    /// the same parts and its offsets grow with it (sap-kind-fg F02, Model-B 2026-12-06: column 60 from 6.8 to 7.3 m, its
    /// LengthJ from 1.1333 to 1.2167). An offsets row the Engine left as the file has it follows the length the same way.</summary>
    internal static void OffsetsWithLength(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string table = "FRAME OFFSET ALONG LENGTH ASSIGNMENTS";
        if (!now.TryGetValue(table, out var rows) || rows.Count == 0) return;
        static Dictionary<string, (double, double, double)> Joints(Dictionary<string, List<Dictionary<string, string>>> t)
        {
            var d = new Dictionary<string, (double, double, double)>(StringComparer.Ordinal);
            foreach (var r in t.GetValueOrDefault("JOINT COORDINATES") ?? [])
            {
                // A joint given in a system of its own, by its place in GLOBAL (single changes test, 2026-12-23).
                if (!S2k.SapJointSystem.IsGlobal(r) && S2k.SapJointSystem.ToGlobal(r, t.GetValueOrDefault("COORDINATE SYSTEMS") ?? []) is var (gx, gy, gz)) { d.TryAdd(S(r, "Joint"), (gx, gy, gz)); continue; }
                var (x, y, z) = r.ContainsKey("GlobalX") ? (S(r, "GlobalX"), S(r, "GlobalY"), S(r, "GlobalZ")) : (S(r, "XorR"), S(r, "Y"), S(r, "Z"));
                if (double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && double.TryParse(z, NumberStyles.Float, CultureInfo.InvariantCulture, out var c))
                    d.TryAdd(S(r, "Joint"), (a, b, c));
            }
            return d;
        }
        static Dictionary<string, double> Lengths(Dictionary<string, List<Dictionary<string, string>>> t)
        {
            var j = Joints(t);
            var d = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var r in t.GetValueOrDefault("CONNECTIVITY - FRAME") ?? [])
                if (j.TryGetValue(S(r, "JointI"), out var i) && j.TryGetValue(S(r, "JointJ"), out var k))
                    d.TryAdd(S(r, "Frame"), Math.Sqrt(Math.Pow(k.Item1 - i.Item1, 2) + Math.Pow(k.Item2 - i.Item2, 2) + Math.Pow(k.Item3 - i.Item3, 2)));
            return d;
        }
        var oldRows = (was.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        if (oldRows.Count == 0) return;
        var (a0, a1) = (Lengths(was), Lengths(now));
        for (var n = 0; n < rows.Count; n++)
        {
            var r = rows[n]; var f = S(r, "Frame");
            if (!oldRows.TryGetValue(f, out var o) || !a0.TryGetValue(f, out var l0) || !a1.TryGetValue(f, out var l1) || l0 <= 0 || Math.Abs(l1 - l0) <= 1e-9 * l0) continue;
            string[] keys = r.ContainsKey("LengthI") ? ["LengthI", "LengthJ"] : ["Offset1", "Offset2"];
            string[] okeys = o.ContainsKey("LengthI") ? ["LengthI", "LengthJ"] : ["Offset1", "Offset2"];
            if (!keys.Zip(okeys).All(k => double.TryParse(S(r, k.First), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.TryParse(S(o, k.Second), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && Math.Abs(v - w) <= 1e-9 * Math.Max(1, Math.Abs(w)))) continue;
            var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
            foreach (var k in keys) c[k] = (D(r, k) * l1 / l0).ToString("R", CultureInfo.InvariantCulture);
            rows[n] = c;
        }
    }

    /// <summary>SAP2000 has no stories: the group of a story's name the Engine writes for its new objects (as it does when
    /// it makes a SAP2000 model of an ETABS one) is not a group SAP2000 would make. Left in, the first save added group
    /// Story3 to Model-B with a new brace, and the next save "deleted" it (every-command run, 2026-12-06). A group of a
    /// story's name the engineer made (Define > Groups) or the file has is kept.</summary>
    internal static void NoStoryGroups(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, StructuralModel target)
    {
        if (!now.TryGetValue("GROUPS 1 - DEFINITIONS", out var groups)) return;
        var own = GroupDefs.Groups(target).Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var filed = (was.GetValueOrDefault("GROUPS 1 - DEFINITIONS") ?? []).Select(r => S(r, "GroupName")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stories = target.Stories.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var off = groups.Select(r => S(r, "GroupName")).Where(n => stories.Contains(n) && !own.Contains(n) && !filed.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (off.Count == 0) return;
        groups.RemoveAll(r => off.Contains(S(r, "GroupName")));
        if (now.TryGetValue("GROUPS 2 - ASSIGNMENTS", out var members)) members.RemoveAll(r => off.Contains(S(r, "GroupName")));
    }

    /// <summary>A new Engine joint at a free joint the file has (within the rounding SourceTables matches by, 1e-5) takes
    /// that joint's name, and the file's row of it is kept as well: two rows of one joint, the second "not written"
    /// (add_walls on Model-B, wall corner 12942 at Y -2.7e-11 / 0, every-command test 2026-12-06). One joint is one row:
    /// the file's. Two rows of one name at different places stay, and are refused.</summary>
    public static void OneRowPerJoint(Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var rows = now.GetValueOrDefault("JOINT COORDINATES") ?? [];
        static (double, double, double)? At(Dictionary<string, string> r)
        {
            static double? Num(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
            var (x, y, z) = r.ContainsKey("GlobalX") ? (S(r, "GlobalX"), S(r, "GlobalY"), S(r, "GlobalZ")) : (S(r, "XorR"), S(r, "Y"), S(r, "Z"));
            return Num(x) is { } a && Num(y) is { } b && Num(z) is { } c ? (a, b, c) : null;
        }
        // The same for a joint's entry in a constraint: the file's row and the Engine's own (with Type=Diaphragm) of one
        // joint in one constraint are one entry (add_template on P01, joint 2830~1 in D1_CPM-Roof, 2026-12-06).
        if (now.TryGetValue("JOINT CONSTRAINT ASSIGNMENTS", out var entries))
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            entries.RemoveAll(r => !seen.Add(S(r, "Joint") + "|" + S(r, "Constraint")));
        }
        // And a constraint the file has and the Engine writes again (D1_CPM-Roof, the same add_template): one definition.
        foreach (var t in now.Keys.Where(t => t.StartsWith("CONSTRAINT DEFINITIONS", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            now[t].RemoveAll(r => !seen.Add(S(r, "Name")));
        }
        var first = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        rows.RemoveAll(r =>
        {
            if (!first.TryGetValue(S(r, "Joint"), out var f)) { first[S(r, "Joint")] = r; return false; }
            return At(f) is { } p && At(r) is { } q && Math.Max(Math.Abs(p.Item1 - q.Item1), Math.Max(Math.Abs(p.Item2 - q.Item2), Math.Abs(p.Item3 - q.Item3))) <= 1e-5;
        });
    }

    /// <summary>The same, from SAP2000's own tables of the model wanted (a .$2k SAP2000 wrote, or the text of another
    /// .SDB): the file's tables as SAP2000 exports them are the base.</summary>
    public static Result Save(string source, Dictionary<string, List<Dictionary<string, string>>> now, string output)
    {
        var file = ProgramFile.Read(source);
        var was = CsiTableText.Parse(SdbModel.S2k(file).Text);
        // An area of more than four corners stands on several rows in SAP2000's text: one row here, on both sides.
        foreach (var t in new[] { was, now }) if (t.TryGetValue("CONNECTIVITY - AREA", out var areas)) t["CONNECTIVITY - AREA"] = S2kReader.WholeAreas(areas);
        return Save(file, Path.GetFileNameWithoutExtension(source), was, now, output);
    }

    static Result Save(ProgramFile file, string title, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, string output,
        List<(string What, Action<SdbEdits>? Step, string? Refusal)>? codes = null, byte[]? shapes = null, List<Dictionary<string, string>>? foundations = null, IReadOnlySet<string>? coded = null, List<(string What, Action<SdbEdits> Step)>? relabels = null, List<Dictionary<string, string>>? assemblies = null)
    {
        var refused = new List<string>();
        var edits = new List<string>();
        using var filletUnits = new FilletUnits(SapPushover.Metre(S(now.GetValueOrDefault("PROGRAM CONTROL")?.FirstOrDefault() ?? [], "CurrUnits")));
        RodSizes(now);
        NumbersOfFile(was, now);
        CrossedAreas(was, now, edits);
        // SAP2000's file has the preferences of the one code each design uses. Those set for a code the engineer then changed again stopped the save (2026-12-31).
        var inUse = SapKept.CodesOf(now).ToDictionary(c => c.Kind, c => SapDesign.TableCode(c.Kind, c.Code), StringComparer.OrdinalIgnoreCase);
        foreach (var t in now.Keys.Where(t => t.StartsWith("PREFERENCES - ", StringComparison.OrdinalIgnoreCase) && !was.ContainsKey(t)).ToList())
            if (SapDesign.Of(t) is var (kind, code) && inUse.TryGetValue(kind, out var used) && !used.Equals(code, StringComparison.OrdinalIgnoreCase))
            {
                now.Remove(t);
                edits.Add($"the {kind.ToLowerInvariant()} design preferences typed for {code} are left out: the model's code is {used}, and the file has that one's only");
            }
        // A joint given in a system of its own keeps it (C2b); the plan works on its place in GLOBAL.
        static Dictionary<string, Dictionary<string, string>> Joints(Dictionary<string, List<Dictionary<string, string>>> t) => (t.GetValueOrDefault("JOINT COORDINATES") ?? []).GroupBy(r => S(r, "Joint")).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        var filed = Joints(was);
        static string InOwn(Dictionary<string, string> r) => $"{S(r, "CoordSys")}|{S(r, "CoordType")}|{S(r, "XorR")}|{S(r, "Y")}|{S(r, "T")}|{S(r, "Z")}";
        var ownSystems = Joints(now).Where(kv => !S2k.SapJointSystem.IsGlobal(kv.Value) && !(filed.TryGetValue(kv.Key, out var o) && InOwn(o) == InOwn(kv.Value))).Select(kv => (Joint: kv.Key, Row: kv.Value)).ToList();
        YieldStresses(now);
        HighwayRadii(now);
        ShearModuli(was, now);
        PlaneAreaDesign(was, now);
        // A rotation's scale factor stands under RotAccSF, a translation's under TransAccSF: a load whose direction alone was changed keeps its factor.
        foreach (var r in now.Where(t => t.Key.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase) && t.Key.EndsWith("LOAD ASSIGNMENTS", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value))
        {
            var direction = S(r, "LoadName").Replace("Accel ", "", StringComparison.OrdinalIgnoreCase);
            if (!S(r, "LoadType").StartsWith("Accel", StringComparison.OrdinalIgnoreCase) && r.ContainsKey("LoadType") || direction is not ("U1" or "U2" or "U3" or "R1" or "R2" or "R3")) continue;
            var (right, other) = direction[0] == 'R' ? ("RotAccSF", "TransAccSF") : ("TransAccSF", "RotAccSF");
            if (S(r, right).Length == 0 && S(r, other).Length > 0) { r[right] = S(r, other); r.Remove(other); }
        }
        // Design settings with no known place in the file are kept beside it, not refused (Ahmed 2026-12-24).
        // Those whose place is known by its default go into the file, as not proven (SapPlaces, 2026-12-30).
        var (kept, placed) = SapPlaces.Split(SapKept.TakeOut(now), now);
        var (keptBefore, placedBefore) = SapPlaces.Split(SapKept.TakeOut(was), was);
        // A steel frame's lateral braces are in its overwrites (SapBracing, 2026-12-30).
        (kept, var braces) = SapBracing.Split(kept, now);
        (keptBefore, var bracesBefore) = SapBracing.Split(keptBefore, was);
        // Records of their own: fireproofing, virtual work sets, the undeformed geometry (SapRecords, 2026-12-31).
        SapRecords.Content records, recordsBefore;
        (kept, records) = SapRecords.Split(kept, now);
        (_, recordsBefore) = SapRecords.Split(keptBefore, was);
        var designs = DesignCodes(file, was, now, refused);
        var planned = AsExported(was, now);
        // A joint nothing uses any more is left out here (a level moved onto another took a solid), so a case that watched it watches none.
        NoGoneMonitors(was, planned, now);
        // A load case given another type is planned as a new one of that type, the file's own set aside; the new one takes its place, so
        // combinations and stages stay on it (single changes test, 2026-12-23).
        var retyped = Retyped(was, planned);
        if (retyped.Count > 0)
        {
            var names = retyped.Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
            was = was.ToDictionary(t => t.Key, t => t.Key.Equals("LOAD CASE DEFINITIONS", StringComparison.OrdinalIgnoreCase) || t.Key.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase) ? t.Value.Where(r => !names.Contains(S(r, "Case"))).ToList()
                // The new one is in no design's automatic combinations until it is put there (one-file test, 2027-01-02).
                : t.Key.StartsWith("AUTO COMBINATION OPTION DATA 02", StringComparison.OrdinalIgnoreCase) ? t.Value.Where(r => !names.Contains(S(r, "LCName"))).ToList() : t.Value, was.Comparer);
        }
        var plan = Plan(was, planned, refused, edits, out var addedPatterns);
        // SAP2000's analysis options say which way the geometry is changed; it follows what Modify Undeformed Geometry did (UG1 to UG3).
        foreach (var r in now.GetValueOrDefault("ANALYSIS OPTIONS") ?? []) if (r.ContainsKey("GeomMod")) r["GeomMod"] = records.Shape.Kind switch { 1 => "Target Displacement", 2 => "Scaled Mode Shape", _ => "None" };
        foreach (var step in NotesTyped(was, planned)) { plan.Add(step); edits.Add(step.Item1); }
        plan.InsertRange(0, retyped.Select(x => ($"load case {x.Name}: {x.Was} -> {x.To}", (Action<SdbEdits>)(e => e.SetCaseAside(x.Name)))));
        edits.InsertRange(0, retyped.Select(x => $"load case {x.Name}: {x.Was} -> {x.To}"));
        // The code first: its preferences are changed after it.
        plan.InsertRange(0, designs);
        edits.InsertRange(0, designs.Select(d => d.What));
        // Whether a joint is a special one (it stays when nothing is joined to it): only where nothing else of its row differs, as a row the
        // Engine writes afresh says No for every joint.
        foreach (var (joint, r) in Joints(now))
        {
            if (!filed.TryGetValue(joint, out var o) || S(r, "SpecialJt") is not ("Yes" or "No") || S(o, "SpecialJt").Length == 0 || S(r, "SpecialJt") == S(o, "SpecialJt")
                || r.Any(kv => kv.Key != "SpecialJt" && Value(kv.Value) != Value(S(o, kv.Key)))) continue;
            var special = S(r, "SpecialJt") == "Yes";
            var what = $"joint {joint} {(special ? "made" : "no longer")} a special joint";
            plan.Add((what, e => e.SetSpecialJoint(joint, special)));
            edits.Add(what);
        }
        foreach (var (joint, r) in ownSystems)
        {
            var round = S(r, "CoordType").StartsWith("Cyl", StringComparison.OrdinalIgnoreCase);
            var system = S(r, "CoordSys").Length > 0 ? S(r, "CoordSys") : "GLOBAL";
            var what = $"joint {joint} given in {system}{(round ? ", by radius and angle" : "")}";
            plan.Add((what, e => e.SetJointSystem(joint, system, round, D(r, "XorR"), D(r, round && S(r, "T").Length > 0 ? "T" : "Y"), D(r, "Z"))));
            edits.Add(what);
        }
        // A pattern's seismic or wind code, after the pattern itself (SdbSave.Lateral.cs).
        foreach (var (what, step, refusal) in codes ?? [])
            if (step is null) refused.Add(refusal!);
            else { plan.Add((what, step)); edits.Add(what); }
        foreach (var step in SapPlaces.Steps(file, placedBefore, placed).Concat(SapBracing.Steps(bracesBefore, braces, frame => (now.GetValueOrDefault("CONNECTIVITY - FRAME") ?? []).Exists(r => S(r, "Frame") == frame)))) { plan.Add(step); edits.Add(step.What); }
        var (recordSteps, recordsAfter) = SapRecords.Steps(recordsBefore, records);
        foreach (var step in recordSteps) { plan.Add(step); edits.Add(step.What); }
        if (relabels is { Count: > 0 }) { plan.InsertRange(0, relabels); edits.InsertRange(0, relabels.Select(x => x.What)); }
        if (plan.Count > 0 && SafeVersions.NotWritten(file) is { } notWritten) return new Result(false, edits, [notWritten]);
        if (refused.Count > 0) return new Result(false, edits, refused);
        // A file an older save of ours left with its design sections astray is written for that alone (C4, 2027-01-01).
        if (plan.Count == 0 && SdbEdits.DesignSectionsAstray(file) is null) return new Result(false, edits, []) { Kept = kept };

        ProgramModel model;
        SdbEdits writer;
        try
        {
            model = ProgramModel.Open(file);
            writer = new SdbEdits(model, shapes is null ? null : ProgramModel.Open(ProgramFile.Read(shapes)));
            // A changed model has no results any more, as SAP2000 drops them when the engineer unlocks it.
            edits.AddRange(writer.ClearResults().Select(line => "results cleared: " + line));
            if (writer.Mended is { } mended) edits.Add($"design sections of {mended.Moved + mended.Lost.Count:N0} frames put back on the frames' own sections");
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException) { return new Result(false, edits, [e.Message]); }
        var follow = writer.Followers();
        writer.SoilsAsOther();
        foreach (var (what, step) in plan.Append(("what follows the moved joints", _ => follow())).Append(("design overwrites of new frames", e => e.CompleteFrameOverwrites())).Append(("soil materials", e => e.MakeSoils(placed.Where(p => p.IsSoil).Select(p => p.Name).ToHashSet(StringComparer.Ordinal)))).Concat(recordsAfter))
        {
            try { step(writer); writer.PutCasesInPlace(); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException or KeyNotFoundException)
            {
                refused.Add($"{what}: {e.Message}");
            }
        }
        if (refused.Count == 0) refused.AddRange(writer.CasesAside.Select(n => $"load case {n} given another type is not written into the .SDB by the Engine yet"));
        if (refused.Count > 0) return new Result(false, edits, refused);
        var bytes = model.Write();

        // The proof: the written file, read back, holds the Engine's tables.
        var back = Open(ProgramFile.Read(bytes), title);
        // Its tables are worked out once and copied, as each step may change the rows it is given (about a fifth of a save
        // on Model-B went into working them out twice more, 2026-12-23).
        var read = Tables(back);
        var (keptBack, placedBack) = SapPlaces.Split(SapKept.TakeOut(read), read);
        var recordsBack = SapRecords.Split(keptBack, read).Content;
        if ((now.GetValueOrDefault(FrameGeneral) ?? []).Exists(r => r.ContainsKey(DrawnColumn))) DrawnRows(back, read, null);
        var (inFile, inEngine) = (Once(Plain(WithoutAuto(Copy(read), coded))), Once(NewAsSaved(was, Plain(WithoutAuto(Copy(read), coded)), AsExported(WithoutAuto(read, coded), now, readBack: true))));
        var differ = Differences(inFile, inEngine, addedPatterns);
        // The last digit of a number worked out in the file's own units, inches here: 12513.07089 for 12513.07088 refused a footing (2027-01-02).
        if (differ.Count > 0) { inEngine = Copy(inEngine); NumbersOfFile(inFile, inEngine); differ = Differences(inFile, inEngine, addedPatterns); }
        // From SAP2000's own tables (no Engine model), the read-back is checked on SAP2000's tables too.
        // Both sides in plain words, as in the first check: an advanced axes row says fields its choice does not use, and the same axes
        // were refused as different where an area of five corners brings a save here (Model-B, 2026-12-23).
        if (differ.Count > 0) { var own = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(bytes)).Text); SapKept.TakeOut(own); var text = Differences(Plain(WithoutAuto(own, coded)), Plain(Copy(now)), addedPatterns); if (text.Count < differ.Count) differ = text; }
        differ = WithoutKeptNumbers(differ, edits);
        // The foundation properties, which the tables do not carry, read back as the Engine has them.
        if (foundations is not null)
        {
            var got = SapFoundations.Properties(back);
            foreach (var r in foundations)
                if (got.Find(g => g.GetValueOrDefault("Name") == r.GetValueOrDefault("Name")) is not { } g || !SdbEdits.SameFoundation(g, r)) differ.Add($"foundation property {r.GetValueOrDefault("Name")} is not the Engine's");
            foreach (var g in got)
                if (!foundations.Exists(r => r.GetValueOrDefault("Name") == g.GetValueOrDefault("Name"))) differ.Add($"foundation property {g.GetValueOrDefault("Name")} is still in the file");
        }
        if (assemblies is not null)
        {
            var got = SapFoundationAssemblies.Of(back);
            foreach (var r in assemblies) if (!got.Exists(g => g["Name"] == r["Name"] && g["Property"] == r["Property"])) differ.Add($"foundation assembly {r["Name"]} is not the Engine's");
            foreach (var g in got) if (!assemblies.Exists(r => r["Name"] == g["Name"])) differ.Add($"foundation assembly {g["Name"]} is still in the file");
        }
        differ.AddRange(SapPlaces.Lost(placed, placedBack));
        differ.AddRange(SapRecords.Lost(records, recordsBack));
        if (differ.Count > 0) return new Result(false, edits, differ.Select(d => "read back: " + d).Take(12).ToList());
        var temp = output + ".writing";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, output, overwrite: true);
        // The solver's files of the old results go, as SAP2000 deletes them when it unlocks a model.
        if (edits.Any(e => e.StartsWith("results cleared", StringComparison.Ordinal)))
            try { SdbEdits.DeleteResultFiles(output); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new Result(true, edits, [], kept.Count > 0 ? Open(ProgramFile.Read(bytes), title, kept) : back) { NotProven = writer.Unproven, Kept = kept };
    }

    /// <summary>An area whose edges cross is taken off, as SAP2000 does: one drawn so is not in its model at all (PC script G1, SAP2000 26.3, 2026-12-31), one moved so was gone after its own save (AR1).
    /// Its joints stay, and the save says which area it was.</summary>
    public static void CrossedAreas(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, List<string> edits)
    {
        static HashSet<string> Crossed(Dictionary<string, List<Dictionary<string, string>>> t)
        {
            var at = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (var r in t.GetValueOrDefault("JOINT COORDINATES") ?? [])
                if (S(r, "GlobalX").Length > 0) at[S(r, "Joint")] = [D(r, "GlobalX"), D(r, "GlobalY"), D(r, "GlobalZ")];
                else if (S2k.SapJointSystem.IsGlobal(r)) at[S(r, "Joint")] = [D(r, "XorR"), D(r, "Y"), D(r, "Z")];
            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var area in (t.GetValueOrDefault("CONNECTIVITY - AREA") ?? []).GroupBy(r => S(r, "Area")))
            {
                var joints = area.SelectMany(r => new[] { "Joint1", "Joint2", "Joint3", "Joint4" }.Select(k => S(r, k))).Where(j => j.Length > 0).ToList();
                if (joints.Count >= 4 && joints.TrueForAll(at.ContainsKey) && SdbEdits.EdgesCross([.. joints.Select(j => at[j])])) found.Add(area.Key);
            }
            return found;
        }
        var gone = Crossed(now);
        if (gone.Count > 0) gone.ExceptWith(Crossed(was));
        if (gone.Count == 0) return;
        foreach (var table in now.Keys.ToList())
        {
            var groups = table.StartsWith("GROUPS 2", StringComparison.OrdinalIgnoreCase);
            if (now[table].RemoveAll(r => gone.Contains(groups ? S(r, "ObjectType") == "Area" ? S(r, "ObjectLabel") : "" : S(r, "Area").Length > 0 ? S(r, "Area") : S(r, "AreaName"))) > 0 && now[table].Count == 0) now.Remove(table);
        }
        foreach (var area in gone.Order(StringComparer.Ordinal)) edits.Add($"area {area} is taken off, because its edges cross: SAP2000 keeps no such area. To keep it, put its corners in order round its edge and save again");
    }

    /// <summary>A Highway Curve in plan is given by its length; SAP2000 works out its radius, the length over the angle the line turns there (learn-curve-highway, 2026-12-31).</summary>
    static void HighwayRadii(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        foreach (var r in tables.GetValueOrDefault("GENERAL REFERENCE LINE 03 - ELEVATION POINTS") ?? [])
            if (S(r, "CurveType").Equals("Highway Curve", StringComparison.OrdinalIgnoreCase) && S(r, "Radius").Length == 0) r["Radius"] = "0";
        foreach (var line in (tables.GetValueOrDefault("GENERAL REFERENCE LINE 02 - PLAN POINTS") ?? []).GroupBy(r => S(r, "GRLName")).Select(g => g.ToList()))
            for (var k = 1; k < line.Count - 1; k++)
                if (S(line[k], "CurveType").Equals("Highway Curve", StringComparison.OrdinalIgnoreCase)
                    && SdbEdits.Turn(D(line[k - 1], "X"), D(line[k - 1], "Y"), D(line[k], "X"), D(line[k], "Y"), D(line[k + 1], "X"), D(line[k + 1], "Y")) is > 1e-9 and var turn)
                    line[k]["Radius"] = E2k.E2kText.Number(D(line[k], "CurveLength") / turn);
    }

    /// <summary>The coupled Von Mises table shows a material's expected yield again (a tendon's own): it follows the strength the Engine set, each temperature's its own (DB-TD-ST).</summary>
    static void YieldStresses(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        // A material given at several temperatures has a row for each here and in its strengths, in the same order: each row
        // follows its own temperature's strength, not the first one's (DB-TD-ST: 33000 at 300 degrees became 38668.8, 2026-12-23).
        // Only the strengths of the material's own type: one that was a tendon before still had its row (one-file test, 2027-01-02).
        var types = (tables.GetValueOrDefault("MATERIAL PROPERTIES 01 - GENERAL") ?? []).GroupBy(r => S(r, "Material")).ToDictionary(g => g.Key, g => S(g.First(), "Type").ToUpperInvariant(), StringComparer.Ordinal);
        foreach (var rows in (tables.GetValueOrDefault("MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA") ?? []).GroupBy(r => S(r, "Material")))
            foreach (var (table, key) in new[] { ("MATERIAL PROPERTIES 03A - STEEL DATA", "EffFy"), ("MATERIAL PROPERTIES 03E - REBAR DATA", "EffFy"), ("MATERIAL PROPERTIES 03F - TENDON DATA", "Fy"),
                ("MATERIAL PROPERTIES 03C - ALUMINUM DATA", "Fcy"), ("MATERIAL PROPERTIES 03D - COLD FORMED DATA", "Fy") })
            {
                if (types.GetValueOrDefault(rows.Key) is { Length: > 0 } type && !table.Replace(" ", "").EndsWith("-" + type.Replace(" ", "") + "DATA", StringComparison.Ordinal)) continue;
                var own = (tables.GetValueOrDefault(table) ?? []).Where(x => S(x, "Material") == rows.Key).ToList();
                if (own.Count != rows.Count()) continue;
                foreach (var (r, strength) in rows.Zip(own))
                    if (S(strength, key).Length > 0 && r.ContainsKey("YieldStress")) r["YieldStress"] = S(strength, key);
            }
    }

    /// <summary>A value SAP2000 has no box for by itself is set the way its user gets it: through the value it follows, or together with the
    /// choice it counts under (Ahmed 2026-12-24: do what the SAP2000 user does, not say it is not allowed). Each is a step of its own in the
    /// save's list, so the answer names what else changed.</summary>
    public static void FollowedValues(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        List<Dictionary<string, string>> Now(string table) => now.GetValueOrDefault(table) ?? [];
        ILookup<string, Dictionary<string, string>> Was(string table, string key) => (was.GetValueOrDefault(table) ?? []).ToLookup(r => S(r, key), StringComparer.Ordinal);
        bool Same(Dictionary<string, string> a, Dictionary<string, string> b, string k) => Value(S(a, k)) == Value(S(b, k));

        // A response spectrum case has no start in SAP2000's table, only its modal case. The Engine writes Zero for one it changed and renamed
        // (define_load_case with "was", options run on Model-B and P01, 2026-12-24).
        foreach (var r in Now("LOAD CASE DEFINITIONS").Where(r => S(r, "Type") == "LinRespSpec" && S(r, "InitialCond").Equals("Zero", StringComparison.OrdinalIgnoreCase) && S(r, "ModalCase").Length > 0))
            r.Remove("InitialCond");

        // An isotropic material's shear modulus typed: Poisson's ratio that gives it.
        const string mechanical = "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", general = "MATERIAL PROPERTIES 01 - GENERAL";
        var isotropic = Now(general).Where(r => S(r, "SymType").Equals("Isotropic", StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "Material")).ToHashSet(StringComparer.Ordinal);
        var had = Was(mechanical, "Material");
        foreach (var rows in Now(mechanical).Where(r => isotropic.Contains(S(r, "Material"))).GroupBy(r => S(r, "Material")))
            foreach (var (r, old) in rows.Zip(had[rows.Key]))
                if (!Same(r, old, "G12") && Same(r, old, "E1") && Same(r, old, "U12") && D(r, "G12") > 0 && D(r, "E1") / (2 * D(r, "G12")) - 1 is > -1 and < 0.5 and var u)
                    (r["U12"], r["G12"]) = (N(u), N(D(r, "E1") / (2 * (1 + u))));

        // SAP2000 26.3 has no FEMA 356 hinges: it makes each one given the ASCE 41-13 one of its kind (HA2a to HA2c), and so does the save. The
        // Engine's own concrete beam M3 hinge is such a row, at a place on its frame.
        var firstCase = S((now.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? []).FirstOrDefault(r => S(r, "Type") == "LinStatic" && S(r, "DesignType").Equals("Dead", StringComparison.OrdinalIgnoreCase))
            ?? Now("LOAD CASE DEFINITIONS").FirstOrDefault(r => S(r, "Type") == "LinStatic") ?? [], "Case");
        var spreads = Now(SdbHingeSpread.Table).ToList();
        foreach (var (fema, asce) in SdbAutoHinge.Fema)
        {
            var filed = (was.GetValueOrDefault(fema) ?? []).Select(Row).ToHashSet(StringComparer.Ordinal);
            var given = Now(fema).Where(r => !filed.Contains(Row(r))).ToList();
            if (given.Count == 0) continue;
            now[fema] = [.. Now(fema).Except(given)];
            if (now[fema].Count == 0) now.Remove(fema);
            now[asce] = [.. Now(asce), .. given.Select(r => new Dictionary<string, string>(r.Where(kv => kv.Key != "CompType"), StringComparer.OrdinalIgnoreCase))];
            foreach (var f in given.Where(r => S(r, "RelDist").Length > 0 || S(r, "DistType").Length > 0).Select(r => S(r, "Frame")).Distinct(StringComparer.Ordinal).ToList())
            {
                spreads.RemoveAll(r => S(r, "Frame") == f);
                spreads.Add(new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = f, ["HgeDistrTyp"] = "User Defined" });
            }
        }
        // The automatic hinges and the spread of a frame's hinges as SAP2000 exports them: the fields its choices use, in its own words. A row that can't
        // be read stays as it is, for the save to say why.
        var automatic = SdbAutoHinge.Tables.SelectMany(Now).Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
        if (spreads.Count > 0 || automatic.Count > 0)
        {
            var plain = new List<Dictionary<string, string>>();
            Dictionary<string, string> AsRow(string frame, IEnumerable<(string Field, string Value)> fields) => new([new("Frame", frame), .. fields.Select(f => KeyValuePair.Create(f.Field, f.Value))], StringComparer.OrdinalIgnoreCase);
            foreach (var r in spreads) plain.Add(SdbHingeSpread.Read(r, out _) is { } spread ? AsRow(S(r, "Frame"), spread.Row()) : r);
            foreach (var f in automatic.Where(f => !plain.Exists(r => S(r, "Frame") == f))) plain.Add(AsRow(f, new SdbHingeSpread(1).Row()));
            now[SdbHingeSpread.Table] = plain;
            var placed = plain.Where(r => S(r, "HgeDistrTyp") == "User Defined").Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
            foreach (var table in SdbAutoHinge.Tables.Where(t => Now(t).Count > 0))
                now[table] = [.. Now(table).Select(r => SdbAutoHinge.Read(table, r, firstCase, out _) is { } h ? AsRow(S(r, "Frame"), h.Row(placed.Contains(S(r, "Frame")))) : r)];
        }

        // The Von Mises yield stress typed: it is the material's own expected yield, or its yield.
        const string mises = "MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA";
        var yields = Was(mises, "Material");
        foreach (var (table, key) in new[] { ("MATERIAL PROPERTIES 03A - STEEL DATA", "EffFy"), ("MATERIAL PROPERTIES 03E - REBAR DATA", "EffFy"), ("MATERIAL PROPERTIES 03F - TENDON DATA", "Fy"), ("MATERIAL PROPERTIES 03D - COLD FORMED DATA", "Fy") })
        {
            var strengths = Was(table, "Material");
            foreach (var rows in Now(mises).GroupBy(r => S(r, "Material")))
                foreach (var ((r, old), (own, before)) in rows.Zip(yields[rows.Key]).Zip(Now(table).Where(x => S(x, "Material") == rows.Key).Zip(strengths[rows.Key])))
                    if (S(r, "YieldStress").Length > 0 && !Same(r, old, "YieldStress") && Same(own, before, key)) own[key] = S(r, "YieldStress");
        }

        // A case moved to a list of automatic combinations it is in already leaves the one it was in.
        const string listed = "AUTO COMBINATION OPTION DATA 02 - USER DATA";
        if (now.TryGetValue(listed, out var cases)) now[listed] = cases.DistinctBy(r => (S(r, "DesignType"), S(r, "LCName"), S(r, "LSType"))).ToList();

        // A section cut's axis vector typed counts once its axis is given by a vector.
        const string cutAxes = "SECTION CUTS 2 - ADVANCED LOCAL AXES";
        var axes = Was(cutAxes, "SectionCut");
        foreach (var r in Now(cutAxes))
            if (axes[S(r, "SectionCut")].FirstOrDefault() is { } old)
                foreach (var (option, vector) in new[] { ("AxOption1", "AxVec"), ("PlOption1", "PlVec") })
                    if (S(r, option) != "User Vector" && Same(r, old, option) && new[] { "X", "Y", "Z" }.Any(x => !Same(r, old, vector + x))) r[option] = "User Vector";

        // The distance along the frame typed on a load placed by relative distances: the relative distance that gives it.
        var framesNow = new Lazy<Dictionary<string, Dictionary<string, string>>>(() => Now("CONNECTIVITY - FRAME").GroupBy(r => S(r, "Frame"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));
        var jointsNow = new Lazy<Dictionary<string, Dictionary<string, string>>>(() => Now("JOINT COORDINATES").GroupBy(r => S(r, "Joint"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));
        double? LengthOf(string frame)
        {
            if (!framesNow.Value.TryGetValue(frame, out var f)) return null;
            double[]? At(string end) => jointsNow.Value.TryGetValue(S(f, end), out var j) && S(j, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) && S(j, "CoordType").StartsWith("Cart", StringComparison.OrdinalIgnoreCase)
                && new[] { "XorR", "Y", "Z" }.All(k => S(j, k).Length > 0) ? [D(j, "XorR"), D(j, "Y"), D(j, "Z")] : null;
            return At("JointI") is { } i && At("JointJ") is { } k && Math.Sqrt(i.Zip(k).Sum(x => (x.First - x.Second) * (x.First - x.Second))) is > 0 and var length ? length : null;
        }
        foreach (var table in new[] { "FRAME LOADS - DISTRIBUTED", "FRAME LOADS - POINT" })
        {
            static string Load(Dictionary<string, string> r) => S(r, "Frame") + "\n" + S(r, "LoadPat");
            var loads = (was.GetValueOrDefault(table) ?? []).ToLookup(Load, StringComparer.Ordinal);
            foreach (var rows in Now(table).GroupBy(Load))
                foreach (var (r, old) in rows.Zip(loads[rows.Key]))
                {
                    if (!S(r, "DistType").StartsWith("Rel", StringComparison.OrdinalIgnoreCase)) continue;
                    var ends = old.Keys.Where(k => k.StartsWith("AbsDist", StringComparison.OrdinalIgnoreCase)).Select(k => (Abs: k, Rel: "Rel" + k[3..])).ToList();
                    if (ends.Find(e => D(old, e.Rel) > 0 && D(old, e.Abs) > 0) is not { Abs: { } a, Rel: { } b }) continue;
                    // A frame whose end moved has its new length there: a beam aligned to another joint had the end of its load past its own
                    // end, and the save was refused (the 0.5.2 test on s5.sdb, 2027-01-01).
                    var length = LengthOf(S(r, "Frame")) ?? D(old, a) / D(old, b);
                    foreach (var (abs, rel) in ends)
                        if (S(r, abs).Length > 0 && !Same(r, old, abs) && Same(r, old, rel) && Math.Abs(D(r, abs) / length - D(r, rel)) > 1e-6) r[rel] = N(D(r, abs) / length);
                }
        }

        // SAP2000 keeps a class of its own for every vehicle, by its name and at factor 1. One given another factor became a second class when
        // SAP2000 opened it, C93-HL-1, and the moving load cases took the wrong one (NP5): the second class is made here, and the cases go to it.
        const string classes = "VEHICLES 4 - VEHICLE CLASSES";
        foreach (var r in Now(classes).Where(r => S(r, "VehClass") == S(r, "VehName") && S(r, "ScaleFactor").Length > 0 && D(r, "ScaleFactor") != 1).ToList())
        {
            var vehicle = S(r, "VehName");
            var k = 1;
            while (Now(classes).Exists(c => S(c, "VehClass") == $"{vehicle}-{k}")) k++;
            Now(classes).Add(new(r, StringComparer.OrdinalIgnoreCase) { ["VehClass"] = $"{vehicle}-{k}" });
            r["ScaleFactor"] = "1";
            foreach (var c in Now("CASE - MOVING LOAD 1 - LANE ASSIGNMENTS").Where(c => S(c, "VehClass") == vehicle)) c["VehClass"] = $"{vehicle}-{k}";
        }

        // A friction isolator's axial direction is always nonlinear: SAP2000 made it so when it opened one given as linear (NP5, SC3a, 2026-12-24).
        foreach (var r in Now("LINK PROPERTY DEFINITIONS 08 - SLIDING ISOLATOR").Where(r => S(r, "DOF") == "U1" && S(r, "Fixed") != "Yes" && S(r, "NonLinear") != "Yes"))
        {
            r["NonLinear"] = "Yes";
            foreach (var k in new[] { "TransK", "TransC" }) if (S(r, k).Length == 0) r[k] = "0";
        }
        // The stiffness and damping a link takes in linear cases are asked only once a direction of it is nonlinear.
        var nonlinear = now.Where(t => t.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Where(r => S(r, "NonLinear") == "Yes").Select(r => S(r, "Link")).ToHashSet(StringComparer.Ordinal);
        foreach (var r in Now("LINK PROPERTY DEFINITIONS 01 - GENERAL").Where(r => !nonlinear.Contains(S(r, "Link")))) { r.Remove("StiffLOpt"); r.Remove("StiffDOpt"); }

        // Periods typed under a country's Eurocode 8 values: SAP2000 opens them only for the country Other, and put a country's own back (NP6).
        const string eurocode = "FUNCTION - RESPONSE SPECTRUM - EUROCODE8 2004";
        var spectra = Was(eurocode, "Name");
        foreach (var r in Now(eurocode))
            if (S(r, "Country") is { Length: > 0 } country && country != "Other" && spectra[S(r, "Name")].FirstOrDefault() is { } old && Same(r, old, "Country") && Same(r, old, "GroundType") && Same(r, old, "SpecType") && Same(r, old, "Direction")
                && new[] { "SoilFact", "Tb", "Tc", "Td", "LBFact", "AvgOverAg" }.Any(k => !Same(r, old, k))) r["Country"] = "Other";

        // A lane's fraction of the span typed: the choice it belongs to.
        const string lanes = "LANE DEFINITION DATA";
        var hadLanes = Was(lanes, "Lane");
        foreach (var rows in Now(lanes).GroupBy(r => S(r, "Lane")))
            foreach (var (r, old) in rows.Zip(hadLanes[rows.Key]))
                foreach (var (option, number) in new[] { ("DiscSpan", "DiscSpanFac"), ("DiscLane", "DiscLaneFac") })
                    if (S(r, option) == "No" && Same(r, old, option) && S(r, number).Length > 0 && !Same(r, old, number)) r[option] = "Yes";

        // A case's design type or action typed is the user's own choice: left to the program, SAP2000 works it out again (NP6). One the Engine
        // worked out anew because a pattern or the case's own kind changed stays the program's.
        const string patterns = "LOAD PATTERN DEFINITIONS", defined = "LOAD CASE DEFINITIONS";
        var typed = Was(patterns, "LoadPat");
        if (Now(patterns).TrueForAll(r => typed[S(r, "LoadPat")].FirstOrDefault() is not { } old || Same(r, old, "DesignType")))
        {
            var hadCases = Was(defined, "Case");
            foreach (var r in Now(defined))
                if (hadCases[S(r, "Case")].FirstOrDefault() is { } old && Same(r, old, "Type"))
                    foreach (var (option, word) in new[] { ("DesTypeOpt", "DesignType"), ("DesActOpt", "DesignAct") })
                    {
                        // A staged, steady state or power spectral density case's action follows its loads by itself, Other without and
                        // Non-Composite with some (S08, V5): that change is the program's own, not the user's.
                        if (option == "DesActOpt" && S(r, "Type").ToUpperInvariant() is "STAGEDCONST" or "LINSTEADY" or "LINPOWER" && S(r, word) is "Other" or "Non-Composite") continue;
                        if (S(r, option) == "Prog Det" && Same(r, old, option) && S(r, word).Length > 0 && !Same(r, old, word)) r[option] = "User";
                    }
        }

        // A case started from a linear one: SAP2000 starts a case only from a nonlinear one, so its user makes a nonlinear copy of the
        // linear case, with the same loads, and starts from that. The linear case and what uses it stay.
        const string definitions = "LOAD CASE DEFINITIONS", assigned = "CASE - STATIC 1 - LOAD ASSIGNMENTS";
        var definedBefore = Was(definitions, "Case");
        foreach (var r in Now(definitions).ToList())
        {
            var start = S(r, "InitialCond");
            if (start.Length == 0 || S(definedBefore[S(r, "Case")].FirstOrDefault() ?? [], "InitialCond") == start || Now(definitions).Find(c => S(c, "Case") == start) is not { } from || S(from, "Type") != "LinStatic") continue;
            var name = start + "-NL";
            for (var k = 2; Now(definitions).Exists(c => S(c, "Case") == name && (S(c, "Type") != "NonStatic" || definedBefore.Contains(name))); k++) name = $"{start}-NL{k}";
            if (!Now(definitions).Exists(c => S(c, "Case") == name))
            {
                now[definitions].Add(new(from, StringComparer.OrdinalIgnoreCase) { ["Case"] = name, ["Type"] = "NonStatic", ["InitialCond"] = "Zero", ["GUID"] = "" });
                now[assigned] = [.. Now(assigned), .. Now(assigned).Where(l => S(l, "Case") == start).Select(l => new Dictionary<string, string>(l, StringComparer.OrdinalIgnoreCase) { ["Case"] = name })];
            }
            r["InitialCond"] = name;
        }
    }

    /// <summary>The frames with a hinge, given by a property or automatic.</summary>
    static HashSet<string> HingedFrames(Dictionary<string, List<Dictionary<string, string>>> tables) =>
        SdbAutoHinge.Tables.Append("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES").SelectMany(t => tables.GetValueOrDefault(t) ?? []).Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);

    /// <summary>Choices that bring a number of their own, which the file keeps while another is chosen: given without it, the number the file
    /// has counts, as it stands in SAP2000's form when the choice is made there.</summary>
    static readonly Dictionary<string, string[]> KeptNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FRAME OUTPUT STATION ASSIGNMENTS"] = ["MaxStaSpcg", "MinNumSta"],
        ["MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA"] = ["IsoHardMod", "KinHardMod", "UltStress", "HardRate"],
    };

    static List<string> WithoutKeptNumbers(List<string> differ, List<string> edits)
    {
        const string inFile = "only in the file: ", inEngine = "only in the Engine: ";
        foreach (var d in differ.Where(d => d.StartsWith(inFile, StringComparison.Ordinal)).ToList())
            foreach (var (table, keys) in KeptNumbers)
            {
                if (!d.StartsWith(inFile + table + ": ", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = d[(inFile.Length + table.Length + 2)..].Split("   ");
                var kept = parts.Where(p => keys.Any(k => p.StartsWith(k + "=", StringComparison.OrdinalIgnoreCase))).ToList();
                string Rest(string line) => string.Join("   ", line[(line.IndexOf(": ", StringComparison.Ordinal) + 2 + table.Length + 2)..].Split("   ").Where(p => !keys.Any(k => p.StartsWith(k + "=", StringComparison.OrdinalIgnoreCase))));
                // The Engine's row has the choice's number and still the one of the choice it had, which the file does not list.
                if (kept.Count > 0 && differ.Find(x => x.StartsWith(inEngine + table + ": ", StringComparison.OrdinalIgnoreCase) && Rest(x).Equals(Rest(d), StringComparison.OrdinalIgnoreCase)
                    && kept.All(p => x.Split("   ").Contains(p, StringComparer.OrdinalIgnoreCase))) is { } both) { differ = differ.Where(x => x != d && x != both).ToList(); break; }
                // The Engine's row has no number for the choice, or still the one of the choice it had.
                if (kept.Count == 0 || differ.Find(x => x.StartsWith(inEngine + table + ": ", StringComparison.OrdinalIgnoreCase) && Rest(x).Equals(Rest(d), StringComparison.OrdinalIgnoreCase)
                    && !kept.Any(p => x.Contains("   " + p[..(p.IndexOf('=') + 1)], StringComparison.OrdinalIgnoreCase))) is not { } engine) continue;
                differ = differ.Where(x => x != d && x != engine).ToList();
                edits.Add($"{parts.First(p => p.StartsWith("Frame=", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Material=", StringComparison.OrdinalIgnoreCase))}: {string.Join(", ", kept)}, the number the file has for this choice");
                break;
            }
        return differ;
    }

    /// <summary>An isotropic material's shear modulus is E / (2 (1 + U)), in SAP2000's form and export both: a row whose E or U
    /// was changed alone takes it (single changes test, 2026-12-23).</summary>
    static void ShearModuli(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string table = "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES";
        var isotropic = (now.GetValueOrDefault("MATERIAL PROPERTIES 01 - GENERAL") ?? []).Where(r => S(r, "SymType").Equals("Isotropic", StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "Material")).ToHashSet(StringComparer.Ordinal);
        var had = (was.GetValueOrDefault(table) ?? []).ToLookup(r => S(r, "Material"));
        foreach (var rows in (now.GetValueOrDefault(table) ?? []).Where(r => isotropic.Contains(S(r, "Material"))).GroupBy(r => S(r, "Material")))
            foreach (var (r, old) in rows.Zip(had[rows.Key]))
                if (S(r, "G12") == S(old, "G12") && S(r, "G12").Length > 0 && (S(r, "E1") != S(old, "E1") || S(r, "U12") != S(old, "U12")))
                    r["G12"] = N(D(r, "E1") / (2 * (1 + D(r, "U12"))));
    }

    /// <summary>An area whose section is a plane or an asolid has no design procedure (sap-vars v023), and has its shell design again once the
    /// section is a shell: SAP2000's row follows the section's type (kind changes test, 2026-12-23).</summary>
    static void PlaneAreaDesign(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string table = "AREA DESIGN PROCEDURES";
        static HashSet<string> Planes(Dictionary<string, List<Dictionary<string, string>>> t) => (t.GetValueOrDefault("AREA SECTION PROPERTIES") ?? []).Where(r => S(r, "AreaType") is "Plane" or "Asolid").Select(r => S(r, "Section")).ToHashSet(StringComparer.Ordinal);
        var (before, after) = (Planes(was), Planes(now));
        if (before.SetEquals(after) && after.Count == 0) return;
        var sections = (now.GetValueOrDefault("AREA SECTION ASSIGNMENTS") ?? []).GroupBy(r => S(r, "Area")).ToDictionary(g => g.Key, g => S(g.First(), "Section"), StringComparer.Ordinal);
        // Out of both sides, or into both: the row comes and goes with the section, with nothing of its own to write.
        foreach (var t in new[] { was, now })
            if (t.TryGetValue(table, out var listed)) t[table] = [.. listed.Where(r => !(sections.TryGetValue(S(r, "Area"), out var section) && after.Contains(section)))];
        // Nor has a plane's own section design parameters or a time-dependent row.
        foreach (var t in new[] { was, now })
            foreach (var own in new[] { "AREA SECTION PROPERTY DESIGN PARAMETERS", "AREA SECTION PROPERTY - TIME DEPENDENT" })
                if (t.TryGetValue(own, out var listed)) t[own] = [.. listed.Where(r => !after.Contains(S(r, "Section")))];
        var rows = now.GetValueOrDefault(table);
        var had = (rows ?? []).Select(r => S(r, "Area")).ToHashSet(StringComparer.Ordinal);
        foreach (var r in (was.GetValueOrDefault("AREA SECTION ASSIGNMENTS") ?? []).ToList())
            if (before.Contains(S(r, "Section")) && sections.TryGetValue(S(r, "Area"), out var section) && section != "None" && !after.Contains(section) && !had.Contains(S(r, "Area")))
            {
                foreach (var t in new[] { was, now })
                {
                    if (!t.TryGetValue(table, out var listed)) t[table] = listed = [];
                    listed.Add(new(StringComparer.OrdinalIgnoreCase) { ["Area"] = S(r, "Area"), ["DesignProc"] = "Concrete Shell Design" });
                }
            }
    }

    /// <summary>A cable or tendon section has one size in the file, its area, and how it is given: a row by diameter gets the area
    /// of that circle, any other the diameter of its area, as SAP2000's own export has them (DB, 2026-12-23).</summary>
    static void RodSizes(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        foreach (var r in new[] { "CABLE SECTION DEFINITIONS", "TENDON SECTION DEFINITIONS" }.SelectMany(t => tables.GetValueOrDefault(t) ?? []))
            if (S(r, "Specify") == "Diameter" && Z(r, "Diameter") > 0 && Math.PI * D(r, "Diameter") * D(r, "Diameter") / 4 is var circle)
            {
                if (!(Math.Abs(Z(r, "Area") / circle - 1) < 1e-9)) r["Area"] = N(circle); // an area that is the circle's already keeps its last digit
            }
            else if (r.ContainsKey("Diameter") && Z(r, "Area") > 0) r["Diameter"] = N(Math.Sqrt(4 * D(r, "Area") / Math.PI));
    }

    /// <summary>Rows whose only difference is the GUID SAP2000 gives a new row are the same row. Notes is free text with
    /// no effect on the model: a new pattern or section copied from a like one carries that one's note (button test,
    /// Ahmed 2026-12-05: no refusals), so it is not compared.</summary>
    /// Numbers are compared to 10 significant digits: the Engine's text writes 12, SAP2000's export 17 (0.478157894737 is
    /// 0.47815789473684234), and the file keeps SAP2000's own double either way.
    static Dictionary<string, List<Dictionary<string, string>>> NewTables() => new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The same tables with rows of their own.</summary>
    static Dictionary<string, List<Dictionary<string, string>>> Copy(Dictionary<string, List<Dictionary<string, string>>> tables) =>
        tables.ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r, r.Comparer)).ToList(), tables.Comparer);

    static IEnumerable<string> RenameNames(Dictionary<string, List<Dictionary<string, string>>> t, string kind) => kind == "function"
        ? t.Where(kv => kv.Key.StartsWith("FUNCTION - ", StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value).Select(r => S(r, "Name")).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)
        : kind == "pattern" ? (t.GetValueOrDefault("LOAD PATTERN DEFINITIONS") ?? []).Select(r => S(r, "LoadPat")).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)
        : kind == "material" ? (t.GetValueOrDefault("MATERIAL PROPERTIES 01 - GENERAL") ?? []).Select(r => S(r, "Material")).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)
        : (t.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? []).Select(r => S(r, "Case")).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal);

    /// <summary>The fields of SAP2000's tables that name a material.</summary>
    static readonly HashSet<string> MaterialFields = new(["Material", "MatProp", "RebarMatL", "RebarMatC", "RebarMat", "RebarMaterial", "Mat", "EncaseMat", "FillMat", "SteelMat", "ConcMat", "WebMat", "TFMat", "BFMat", "ShearMat",
        "TPMaterial", "BPMaterial", "PileMaterial", "MaterialSlb", "MaterialDck"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a field of a row names a function (kind "function") or a load case: never a load pattern's own
    /// field, which may hold the same name as a case.</summary>
    internal static bool NamesIt(string table, Dictionary<string, string> r, string key, string kind)
    {
        if (kind == "function")
            return table.StartsWith("FUNCTION - ", StringComparison.OrdinalIgnoreCase) ? key.Equals("Name", StringComparison.OrdinalIgnoreCase) : key.Equals("Function", StringComparison.OrdinalIgnoreCase);
        if (kind == "pattern")
            return key.Equals("LoadPat", StringComparison.OrdinalIgnoreCase) || key.Equals("LoadName", StringComparison.OrdinalIgnoreCase) && S(r, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase);
        if (kind == "material") return MaterialFields.Contains(key);
        if (kind is "joint" or "frame" or "area" or "solid" && key.Equals("ObjectLabel", StringComparison.OrdinalIgnoreCase)) return S(r, "ObjectType").Equals(kind, StringComparison.OrdinalIgnoreCase);
        if (kind == "joint") return JointField().IsMatch(key) && !key.Equals("SpecialJt", StringComparison.OrdinalIgnoreCase);
        if (kind == "solid") return key.Equals("Solid", StringComparison.OrdinalIgnoreCase);
        if (kind == "group") return key is "GroupName" or "Group" or "LoadGroup";
        if (kind == "frame") return key.Equals("Frame", StringComparison.OrdinalIgnoreCase);
        if (kind == "area") return key.Equals("Area", StringComparison.OrdinalIgnoreCase) && !table.Contains("PROPERT", StringComparison.OrdinalIgnoreCase) && !table.StartsWith("REBAR", StringComparison.OrdinalIgnoreCase) && !table.Contains("DEFINITIONS", StringComparison.OrdinalIgnoreCase);
        if (kind == "area section") return key.Equals("Section", StringComparison.OrdinalIgnoreCase) && table.StartsWith("AREA ", StringComparison.OrdinalIgnoreCase);
        if (kind is "tendon section" or "cable section" or "solid property") return key.Equals(kind == "solid property" ? "SolidProp" : kind == "cable section" ? "CableSect" : "TendonSect", StringComparison.OrdinalIgnoreCase);
        if (kind == "frame section") return key is "SectionName" or "AnalSect" or "DesignSect" or "StartSect" or "EndSect";
        if (table.Equals("LOAD PATTERN DEFINITIONS", StringComparison.OrdinalIgnoreCase) || key.Equals("LoadPat", StringComparison.OrdinalIgnoreCase)) return false;
        if (key.Equals("LoadName", StringComparison.OrdinalIgnoreCase)) return S(r, "LoadType").Equals("Load case", StringComparison.OrdinalIgnoreCase);
        // A case may have the name of a type: P01's own is Live, as its design type is (single changes test, 2026-12-23).
        return !(key.Equals("GUID", StringComparison.OrdinalIgnoreCase) || key.Equals("DesignType", StringComparison.OrdinalIgnoreCase) || key.Equals("Type", StringComparison.OrdinalIgnoreCase)
            || key.Equals("LoadType", StringComparison.OrdinalIgnoreCase) || key.Equals("CaseType", StringComparison.OrdinalIgnoreCase));
    }

    [System.Text.RegularExpressions.GeneratedRegex("^(Joint([IJ]|\\d+)?|[RE]joint|\\w*Jt[12IJ]?)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex JointField();

    /// <summary>What the model names by its place in a list, so another name is one text in the file: its kind, the table that lists it, the
    /// column of its name and the file's list.</summary>
    static readonly (string Kind, string Table, string Key, string List)[] NamedInPlace =
    [
        ("joint", "JOINT COORDINATES", "Joint", "Points"), ("frame section", "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName", "FrameSections"), ("area section", "AREA SECTION PROPERTIES", "Section", "ShellSections"),
        ("frame", "CONNECTIVITY - FRAME", "Frame", "Frames"), ("area", "CONNECTIVITY - AREA", "Area", "Areas"),
        ("group", "GROUPS 1 - DEFINITIONS", "GroupName", "Groups"), ("solid", "CONNECTIVITY - SOLID", "Solid", "Solids"),
        ("tendon section", "TENDON SECTION DEFINITIONS", "TendonSect", "TendonSections"), ("cable section", "CABLE SECTION DEFINITIONS", "CableSect", "CableSections"), ("solid property", "SOLID PROPERTY DEFINITIONS", "SolidProp", "SolidProperties"),
    ];

    /// <summary>The joints, sections, frames and areas the Engine gave another name: one the file has and the Engine has not, whose row in its
    /// own table is a new one's but for the name. Deleted and made again they took their loads and assignments along one by one, and a joint could
    /// not be made where the old one stood (single changes test, 2026-12-23).</summary>
    static Dictionary<string, string> RenamedInPlace(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, string table, string key)
    {
        var (a, b) = (Listed(was, table, key), Listed(now, table, key));
        string But(Dictionary<string, string> r) => ButName(r, key);
        var pairs = GivenNames(was, now, table, key);
        var added = b.Where(kv => !a.ContainsKey(kv.Key)).ToList();
        if (added.Count == 0) return pairs;
        added.RemoveAll(kv => pairs.ContainsValue(kv.Key));
        var by = added.GroupBy(kv => But(kv.Value)).ToDictionary(g => g.Key, g => new Queue<string>(g.Select(kv => kv.Key)));
        foreach (var (old, row) in a.Where(kv => !b.ContainsKey(kv.Key) && !pairs.ContainsKey(kv.Key)))
            if (by.TryGetValue(But(row), out var names) && names.Count > 0) pairs[old] = names.Dequeue();
        // A cable or tendon section or a solid property typed again under its name says only what was typed (its material), and the file all of it: given
        // another name it is the one new row that says nothing else, and the rest stays the file's (one-file test, 2027-01-02).
        if (key is "TendonSect" or "CableSect" or "SolidProp")
            foreach (var (old, row) in a.Where(kv => !b.ContainsKey(kv.Key) && !pairs.ContainsKey(kv.Key)))
                if (added.Where(kv => !pairs.ContainsValue(kv.Key) && kv.Value.All(f => f.Key == key || f.Key is "GUID" or "Notes" || Value(f.Value) == Value(S(row, f.Key)))).Take(2).ToList() is [var one])
                {
                    pairs[old] = one.Key;
                    foreach (var (k, v) in row) if (k is not ("GUID" or "Notes")) one.Value.TryAdd(k, v);
                }
        return pairs;
    }

    /// <summary>Joints have no GUID in the tables. All of them stand where they stood, some under another joint's name, and every frame, area and solid
    /// still joins the same places: they were given new names (Auto Relabel), none was moved (an edit of the file's own joints was taken for moves onto
    /// each other and refused, 2027-01-02).</summary>
    static Dictionary<string, string> JointsGivenNames(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, Dictionary<string, Dictionary<string, string>> a, Dictionary<string, Dictionary<string, string>> b)
    {
        var none = new Dictionary<string, string>(StringComparer.Ordinal);
        if (a.All(j => b.TryGetValue(j.Key, out var same) && ButName(same, "Joint") == ButName(j.Value, "Joint"))) return none;
        var places = b.GroupBy(j => ButName(j.Value, "Joint")).ToDictionary(g => g.Key, g => g.Select(j => j.Key).ToList(), StringComparer.Ordinal);
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, row) in a)
            if (places.TryGetValue(ButName(row, "Joint"), out var at) && at.Count == 1) all[name] = at[0]; else return none;
        if (all.Values.Distinct(StringComparer.Ordinal).Count() != all.Count) return none;
        foreach (var table in new[] { "CONNECTIVITY - FRAME", "CONNECTIVITY - AREA", "CONNECTIVITY - SOLID" })
        {
            List<string> Ends(Dictionary<string, List<Dictionary<string, string>>> t, Func<string, string> name) =>
                [.. (t.GetValueOrDefault(table) ?? []).Select(r => string.Join(' ', r.Where(f => f.Key.StartsWith("Joint", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(f => name(f.Value))))];
            var has = Ends(now, n => n).ToHashSet(StringComparer.Ordinal);
            if (!Ends(was, n => all.GetValueOrDefault(n, n)).TrueForAll(has.Contains)) return none;
        }
        return all.Where(p => p.Key != p.Value).ToDictionary(StringComparer.Ordinal);
    }

    static Dictionary<string, Dictionary<string, string>> Listed(Dictionary<string, List<Dictionary<string, string>>> t, string table, string key) =>
        (t.GetValueOrDefault(table) ?? []).Where(r => S(r, key).Length > 0).GroupBy(r => S(r, key)).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    static string ButName(Dictionary<string, string> r, string key) => Row(r.Where(kv => !kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToDictionary());

    /// <summary>The objects of the file that have another name now, by SAP2000's GUID: a name the file has too may go from one to another
    /// (two swapped, Auto Relabel from 1 up).</summary>
    static Dictionary<string, string> GivenNames(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, string table, string key)
    {
        var (a, b) = (Listed(was, table, key), Listed(now, table, key));
        string But(Dictionary<string, string> r) => ButName(r, key);
        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
        static Dictionary<string, string> Single(Dictionary<string, Dictionary<string, string>> t) => t.Where(r => S(r.Value, "GUID").Length > 0).GroupBy(r => S(r.Value, "GUID"), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Key, StringComparer.OrdinalIgnoreCase);
        var (had, guids) = (Single(a), Single(b));
        foreach (var (id, old) in had) if (guids.TryGetValue(id, out var given) && given != old) pairs[old] = given;
        if (table == "JOINT COORDINATES" && had.Count == 0 && pairs.Count == 0) pairs = JointsGivenNames(was, now, a, b);
        // One the file gives no GUID of its own (made by the Engine) while others are given new names: the row that is its own but for the name.
        if (pairs.Count > 0)
        {
            bool Own(Dictionary<string, string> r) => S(r, "GUID") is { Length: > 0 } id && guids.ContainsKey(id) && had.ContainsKey(id);
            var kept = pairs.Values.ToHashSet(StringComparer.Ordinal);
            var free = b.Where(kv => !Own(kv.Value) && !kept.Contains(kv.Key) && !(a.TryGetValue(kv.Key, out var o) && But(o) == But(kv.Value))).GroupBy(kv => But(kv.Value)).ToDictionary(g => g.Key, g => new Queue<string>(g.Select(kv => kv.Key)));
            foreach (var (old, row) in a.Where(kv => !pairs.ContainsKey(kv.Key) && !Own(kv.Value)))
                if (!(b.TryGetValue(old, out var same) && But(same) == But(row)) && free.TryGetValue(But(row), out var spare) && spare.Count > 0) pairs[old] = spare.Dequeue();
        }
        // One given the name of an object that keeps it was not renamed.
        while (pairs.Where(p => a.ContainsKey(p.Value) && !pairs.ContainsKey(p.Value)).Select(p => p.Key).FirstOrDefault() is { } wrong) pairs.Remove(wrong);
        return pairs;
    }

    static Dictionary<string, List<Dictionary<string, string>>> WithNames(Dictionary<string, List<Dictionary<string, string>>> t, string kind, Dictionary<string, string> names) =>
        t.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => r.Any(f => names.ContainsKey(f.Value) && NamesIt(kv.Key, r, f.Key, kind))
            ? r.ToDictionary(f => f.Key, f => names.TryGetValue(f.Value, out var name) && NamesIt(kv.Key, r, f.Key, kind) ? name : f.Value, StringComparer.OrdinalIgnoreCase) : r).ToList(), StringComparer.OrdinalIgnoreCase);

    static Dictionary<string, List<Dictionary<string, string>>> WithName(Dictionary<string, List<Dictionary<string, string>>> t, string kind, string old, string name)
    {
        var o = NewTables();
        foreach (var (table, rows) in t)
            o[table] = rows.Select(r => r.Any(kv => kv.Value == old && NamesIt(table, r, kv.Key, kind))
                ? r.ToDictionary(kv => kv.Key, kv => kv.Value == old && NamesIt(table, r, kv.Key, kind) ? name : kv.Value, StringComparer.OrdinalIgnoreCase) : r).ToList();
        return o;
    }

    /// <summary>A material given another name and other values in its form is made anew in the Engine, without what only SAP2000 keeps of it (its
    /// GUID, note and damping). The only one gone and the only new one, of one type, are one material: what the Engine's rows leave out is the
    /// file's. Deleted and made again it was refused when a solid property used it (Model-B's 4000Psi, 2026-12-24).</summary>
    static void RenamedMaterial(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string general = "MATERIAL PROPERTIES 01 - GENERAL";
        var (gone, made) = (RenameNames(was, "material").Except(RenameNames(now, "material")).ToList(), RenameNames(now, "material").Except(RenameNames(was, "material")).ToList());
        if (gone.Count != 1 || made.Count != 1) return;
        var (old, mine) = (was[general].First(r => S(r, "Material") == gone[0]), now[general].First(r => S(r, "Material") == made[0]));
        if (S(old, "Type") != S(mine, "Type") || S(old, "SymType") != S(mine, "SymType") || S(mine, "GUID").Length > 0) return;
        foreach (var (table, rows) in was.Where(t => t.Key.StartsWith("MATERIAL PROPERTIES ", StringComparison.OrdinalIgnoreCase)))
        {
            var its = rows.Where(r => S(r, "Material") == gone[0]).ToList();
            var have = (now.GetValueOrDefault(table) ?? []).Where(r => S(r, "Material") == made[0]).ToList();
            if (its.Count == 0) continue;
            if (have.Count == 0)
            {
                if (!now.TryGetValue(table, out var all)) now[table] = all = [];
                all.AddRange(its.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["Material"] = made[0] }));
            }
            else if (its.Count == 1 && have.Count == 1)
                foreach (var (k, v) in its[0]) have[0].TryAdd(k, v);
        }
    }

    /// <summary>The names of a table the file has and the Engine has not, each with the new one whose row has the same GUID.</summary>
    static List<(string Old, string New)> SameGuid(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, string table, string key)
    {
        List<Dictionary<string, string>> Of(Dictionary<string, List<Dictionary<string, string>>> t, Dictionary<string, List<Dictionary<string, string>>> other)
        {
            var others = (other.GetValueOrDefault(table) ?? []).Select(r => S(r, key)).ToHashSet(StringComparer.Ordinal);
            return [.. (t.GetValueOrDefault(table) ?? []).Where(r => S(r, key).Length > 0 && S(r, "GUID").Length > 0 && !others.Contains(S(r, key))).GroupBy(r => S(r, "GUID"), StringComparer.OrdinalIgnoreCase).Where(g => g.Select(r => S(r, key)).Distinct().Count() == 1).Select(g => g.First())];
        }
        var added = Of(now, was).ToDictionary(r => S(r, "GUID"), r => S(r, key), StringComparer.OrdinalIgnoreCase);
        return added.Count == 0 ? [] : [.. Of(was, now).Where(r => added.ContainsKey(S(r, "GUID"))).Select(r => (S(r, key), added[S(r, "GUID")]))];
    }

    /// <summary>The functions and load cases the file has and the Engine has not, each paired with a new one of the
    /// Engine's whose rows, in every table, are the old one's with the name changed.</summary>
    static List<(string Kind, string Old, string New)> Renames(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var found = new List<(string, string, string)>();
        // First those whose own row still has SAP2000's GUID: two renamed in one session name each other (a pattern and its case, a material
        // and a section of it), so neither had the old one's rows but for its own name, and the save was refused (Model-B, 2026-12-23).
        foreach (var (kind, table, key) in new[] { ("material", "MATERIAL PROPERTIES 01 - GENERAL", "Material"), ("pattern", "LOAD PATTERN DEFINITIONS", "LoadPat"), ("case", "LOAD CASE DEFINITIONS", "Case") })
            foreach (var (old, name) in SameGuid(was, now, table, key)) { found.Add((kind, old, name)); was = WithName(was, kind, old, name); }
        foreach (var kind in new[] { "function", "case", "pattern", "material" })
        {
            var a = RenameNames(was, kind).ToHashSet(StringComparer.Ordinal);
            var b = RenameNames(now, kind).ToHashSet(StringComparer.Ordinal);
            var gone = a.Where(n => !b.Contains(n)).ToList();
            var added = b.Where(n => !a.Contains(n)).ToList();
            foreach (var old in gone)
                foreach (var name in added.ToList())
                {
                    var renamed = WithName(was, kind, old, name);
                    bool Same(string table)
                    {
                        static List<string> Mine(IEnumerable<Dictionary<string, string>> rows, string table, string n, string kind) =>
                            rows.Where(r => r.Any(kv => kv.Value == n && NamesIt(table, r, kv.Key, kind))).Select(Row).Order(StringComparer.Ordinal).ToList();
                        return Mine(renamed.GetValueOrDefault(table) ?? [], table, name, kind).SequenceEqual(Mine(now.GetValueOrDefault(table) ?? [], table, name, kind));
                    }
                    // One name in other letters is the same function (a new model's UnifPSD, the blank file's UNIFPSD), whatever else of it changed.
                    if (!(kind == "function" && old.Equals(name, StringComparison.OrdinalIgnoreCase)) && !renamed.Keys.Concat(now.Keys).Distinct(StringComparer.OrdinalIgnoreCase).All(Same)) continue;
                    found.Add((kind, old, name)); added.Remove(name); was = renamed;
                    break;
                }
        }
        return found;
    }

    static string Row(Dictionary<string, string> row) =>
        string.Join("   ", row.Where(kv => !kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("Notes", StringComparison.OrdinalIgnoreCase)).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "=" + Value(kv.Value)));

    // Numbers to 10 significant digits, and to the Engine text's 12 decimals first: a small value such as a 250 x 500
    // beam's I22 (0.000651041667 in the Engine, 0.0006510416667 in SAP2000) has only 9 (every-command test 2026-12-06).
    static string Value(string v) =>
        v.Length > 0 && (char.IsDigit(v[0]) || v[0] is '-' or '.') && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
            ? (Math.Round(d, 12) is var r && r == 0 ? "0" : r.ToString("G10", CultureInfo.InvariantCulture)) : v.ToUpperInvariant(); // SAP2000 names ignore case ("8 (top center)")

    /// <summary>Rows that say one thing in more than one way, said in one: every joint at its place in GLOBAL, whatever system it was given in
    /// (one whose system the model has not stays as it is, to be refused by name), local axes by the fields their choices use, and a
    /// temperature load with its joint pattern (Ahmed 2026-12-23).</summary>
    static Dictionary<string, List<Dictionary<string, string>>> Plain(Dictionary<string, List<Dictionary<string, string>>> t)
    {
        if (t.TryGetValue("JOINT COORDINATES", out var placed) && placed.Exists(r => !S2k.SapJointSystem.IsGlobal(r)))
            t["JOINT COORDINATES"] = placed.Select(r =>
            {
                if (S2k.SapJointSystem.IsGlobal(r) || S2k.SapJointSystem.ToGlobal(r, t.GetValueOrDefault("COORDINATE SYSTEMS") ?? []) is not var (x, y, z)) return r;
                var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["CoordSys"] = "GLOBAL", ["CoordType"] = "Cartesian", ["XorR"] = N(x), ["Y"] = N(y), ["Z"] = N(z), ["GlobalX"] = N(x), ["GlobalY"] = N(y), ["GlobalZ"] = N(z) };
                c.Remove("T");
                return c;
            }).ToList();
        PlainJointAssigns(t);
        // Local axes: an angle row says only the angle (none for 0), and an advanced row only the fields its choices use, whoever wrote it.
        foreach (var kind in new[] { "Frame", "Area", "Link" })
        {
            var (t1, t2) = ($"{kind.ToUpperInvariant()} LOCAL AXES ASSIGNMENTS 1 - TYPICAL", $"{kind.ToUpperInvariant()} LOCAL AXES ASSIGNMENTS 2 - ADVANCED");
            if (t.TryGetValue(t1, out var angles)) t[t1] = [.. angles.Where(r => D(r, "Angle") != 0).Select(r => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [kind] = S(r, kind), ["Angle"] = S(r, "Angle") })];
            if (t.TryGetValue(t2, out var advanced)) t[t2] = [.. advanced.Select(r => SdbEdits.PlainAxesRow(kind, r))];
        }
        if (t.TryGetValue(SdbEdits.SolidAxesTable, out var solidAngles)) t[SdbEdits.SolidAxesTable] = [.. solidAngles.Where(r => SolidAngles.Any(k => D(r, k) != 0))
            .Select(r => new Dictionary<string, string>(SolidAngles.Select(k => KeyValuePair.Create(k, S(r, k) is { Length: > 0 } v ? v : "0")), StringComparer.OrdinalIgnoreCase) { ["Solid"] = S(r, "Solid") })];
        if (t.TryGetValue(SdbEdits.SolidAxes2Table, out var solidAxes)) t[SdbEdits.SolidAxes2Table] = [.. solidAxes.Select(r => SdbEdits.PlainAxesRow("Solid", r))];
        // SAP2000 says SemiRigid=No for every diaphragm once one is semi-rigid, and nothing before (Q4a, Q4b): No and nothing are the same.
        if (t.TryGetValue("CONSTRAINT DEFINITIONS - DIAPHRAGM", out var diaphragms) && diaphragms.Exists(r => r.ContainsKey("SemiRigid") && !Yes(r, "SemiRigid")))
            t["CONSTRAINT DEFINITIONS - DIAPHRAGM"] = [.. diaphragms.Select(r => Yes(r, "SemiRigid") ? r : new Dictionary<string, string>(r.Where(kv => !kv.Key.Equals("SemiRigid", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase))];
        // A strain load says the same, and its value under Strain or Curvature, whichever its component is.
        if (t.TryGetValue("FRAME LOADS - STRAIN", out var strained))
            t["FRAME LOADS - STRAIN"] = [.. strained.Select(r => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Frame"] = S(r, "Frame"), ["LoadPat"] = S(r, "LoadPat"), ["Component"] = S(r, "Component"),
                [Curved(r) ? "Curvature" : "Strain"] = S(r, Curved(r) ? "Curvature" : "Strain") is { Length: > 0 } v ? v : "0", ["JtPattern"] = S(r, "JtPattern") is { Length: > 0 } by ? by : "None" })];
        // An area's loads and springs say every choice, the form's own where a row leaves it out.
        foreach (var (table, _, _) in AreaRecords)
            if (t.TryGetValue(table, out var areaRows)) t[table] = [.. areaRows.Select(r => WholeAreaRow(table, r))];
        if (t.TryGetValue("SOLID SPRING ASSIGNMENTS", out var solidSprings)) t["SOLID SPRING ASSIGNMENTS"] = [.. solidSprings.Select(r => WholeAreaRow("SOLID SPRING ASSIGNMENTS", r))];
        // A solid's loads too: the form leaves the joint pattern out where there is none (full test of 0.5.3, 2027-01-02).
        foreach (var kind in SdbEdits.SolidLoadLists)
            if (kind.List != "SolidGravityLoads" && t.TryGetValue(kind.Table, out var solidRows) && solidRows.Exists(r => S(r, "JtPattern").Length == 0))
                t[kind.Table] = [.. solidRows.Select(r => S(r, "JtPattern").Length > 0 ? r : new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["JtPattern"] = "None" })];
        // A frame's springs in SAP2000's own words, with what their type and direction use; the Engine's form said others until 2026-12-31.
        if (t.TryGetValue("FRAME SPRING ASSIGNMENTS", out var along))
            t["FRAME SPRING ASSIGNMENTS"] = [.. along.Select(WholeFrameSpring)];
        // A joint's coupled springs say all 21 numbers, 0 where the form leaves one out.
        if (t.TryGetValue(SdbEdits.CoupledSpringTable, out var coupled))
            t[SdbEdits.CoupledSpringTable] = [.. coupled.Select(r => { var whole = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase); foreach (var k in SdbEdits.SpringFields) if (S(r, k).Length == 0) whole[k] = "0"; return whole; })];
        // An edge release says only the spring of its own kind: along the edge for a force, about it for a moment.
        if (t.TryGetValue("AREA EDGE RELEASE ASSIGNMENTS", out var released))
            t["AREA EDGE RELEASE ASSIGNMENTS"] = [.. released.Select(r =>
            {
                var known = SdbEdits.EdgeReleases.FirstOrDefault(x => x.Name.Equals(S(r, "ReleasedDOF"), StringComparison.OrdinalIgnoreCase));
                if (known.Name is null) return r;
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Area"] = S(r, "Area"), ["Edge"] = S(r, "Edge"), ["ReleasedDOF"] = known.Name, [known.Spring] = S(r, known.Spring).Length > 0 ? S(r, known.Spring) : "0" };
            })];
        // A temperature load says which joint pattern multiplies it, None for none (C1h, C1i).
        if (t.TryGetValue("FRAME LOADS - TEMPERATURE", out var heated) && heated.Exists(r => S(r, "JtPattern").Length == 0))
            t["FRAME LOADS - TEMPERATURE"] = [.. heated.Select(r => S(r, "JtPattern").Length > 0 ? r : new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["JtPattern"] = "None" })];
        return t;
    }

    /// <summary>The hinge overwrites SAP2000 gives a frame with a hinge (30 saves of 2026-12-23 have this row).</summary>
    static Dictionary<string, string> HingeOverwriteDefaults(string frame) => new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = frame, ["AutoDivide"] = "No", ["NoLoadDrop"] = "No", ["LimNegStiff"] = "0.1" };

    /// <summary>A frame spring's row as SAP2000's table has it: its own words, and only the fields its type and direction use (CK-all, 2026-12-31).</summary>
    static Dictionary<string, string> WholeFrameSpring(Dictionary<string, string> r)
    {
        var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
        void Default(string k, string v) { if (S(c, k).Length == 0) c[k] = v; }
        Default("Type", "Simple"); Default("Dir1Type", "Line 2-3 Plane");
        if (S(c, "Type") == "Link") c["Type"] = "Link Property";
        c["Dir1Type"] = S(c, "Dir1Type") switch { "In 2-3 Plane" => "Line 2-3 Plane", "Parallel to Local Axis" or "Local Axis" => "Object Axes", var w => w };
        var (linked, way) = (S(c, "Type") == "Link Property", S(c, "Dir1Type"));
        if (linked) Default("Axis2Angle", "0"); else { Default("Stiffness", "0"); Default("SimpleType", "Tension and Compression"); }
        if (way == "Object Axes") Default("Dir", "2");
        if (way == "Line 2-3 Plane") Default("Axis1Angle", "0");
        if (way == "User Vector")
        {
            if (S(c, "CoordSys") is "Local" or "") c["CoordSys"] = SdbEdits.SpringLocal;
            foreach (var k in new[] { "VecX", "VecY", "VecZ" }) Default(k, "0");
        }
        foreach (var k in linked ? ["Stiffness", "SimpleType"] : new[] { "LinkProp", "Axis2Angle" }) c.Remove(k);
        if (way != "Object Axes") c.Remove("Dir");
        if (way != "Line 2-3 Plane") c.Remove("Axis1Angle");
        if (way != "User Vector") foreach (var k in new[] { "CoordSys", "VecX", "VecY", "VecZ" }) c.Remove(k);
        if (S(c, "AutoBridge") is "" or "No") { c.Remove("AutoBridge"); c.Remove("BridgeObj"); }
        return c;
    }

    /// <summary>SAP2000's own fields of each table of values a joint, frame or area has (SapObjectTables), by the table's name.</summary>
    static readonly string[] SolidAngles = ["AngleA", "AngleB", "AngleC"];

    static readonly Dictionary<string, HashSet<string>> ObjectFields = Model.SapObjectTables.Tables.GroupBy(t => Model.SapObjectTables.SapName(t.Key), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.SelectMany(t => t.Value.Item3).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

    /// <summary>The tables whose rows are records of an area in a list of their own, with the list.</summary>
    static readonly (string Table, string List, string What)[] AreaRecords = [("AREA LOADS - GRAVITY", "AreaGravityLoads", "gravity load"), ("AREA LOADS - TEMPERATURE", "AreaTemperatureLoads", "temperature load"),
        ("AREA LOADS - UNIFORM TO FRAME", "AreaUniformToFrameLoads", "uniform to frame load"), ("AREA LOADS - PORE PRESSURE", "AreaPorePressureLoads", "pore pressure"), ("AREA LOADS - SURFACE PRESSURE", "AreaPressureLoads", "surface pressure"), ("AREA LOADS - STRAIN", "AreaStrainLoads", "strain load"),
        ("AREA LOADS - ROTATE", "AreaRotateLoads", "rotate load"), ("AREA LOADS - WIND PRESSURE COEFFICIENTS", "AreaWindLoads", "wind pressure coefficient"), ("AREA SPRING ASSIGNMENTS", "AreaSprings", "spring")];

    /// <summary>A row of one of <see cref="AreaRecords"/> with the choices it leaves out: the global system, no joint pattern, two way, a simple
    /// spring in tension and compression, inward from the bottom face.</summary>
    static Dictionary<string, string> WholeAreaRow(string table, Dictionary<string, string> r)
    {
        var c = new Dictionary<string, string>(r.Where(kv => kv.Value.Length > 0), StringComparer.OrdinalIgnoreCase);
        void Default(params (string Key, string Value)[] fields) { foreach (var (k, v) in fields) if (!c.ContainsKey(k)) c[k] = v; }
        switch (table)
        {
            case "AREA LOADS - PORE PRESSURE" or "AREA LOADS - STRAIN": Default(("JtPattern", "None")); break;
            case "AREA LOADS - SURFACE PRESSURE": Default(("Face", "Bottom"), ("JtPattern", "None")); break;
            case "AREA LOADS - WIND PRESSURE COEFFICIENTS": Default(("Windward", "Yes"), ("DistType", "To Joints")); break;
            case "AREA LOADS - ROTATE": break;
            case "AREA LOADS - GRAVITY": Default(("CoordSys", "GLOBAL"), ("MultiplierX", "0"), ("MultiplierY", "0"), ("MultiplierZ", "0")); break;
            case "AREA LOADS - TEMPERATURE":
                Default(("Type", "Temperature"), ("JtPattern", "None"));
                c.Remove(S(c, "Type") == "Gradient" ? "Temp" : "TempGrad3");
                break;
            case "AREA LOADS - UNIFORM TO FRAME":
                Default(("CoordSys", S(c, "Dir") is "1" or "2" or "3" ? "Local" : "GLOBAL"), ("Dir", "Gravity"), ("DistType", "Two way"));
                // This table's own words: X Proj, where Area Loads - Uniform has X Projected (Q6g), and One way.
                c["Dir"] = S(c, "Dir").Replace(" Projected", " Proj", StringComparison.OrdinalIgnoreCase).Replace("Gravity Proj", "Grav Proj", StringComparison.OrdinalIgnoreCase);
                c["DistType"] = SdbEdits.ToFrameWays.FirstOrDefault(w => w.Equals(S(c, "DistType"), StringComparison.OrdinalIgnoreCase)) ?? S(c, "DistType");
                break;
            default:
                // SAP2000 keeps only what the spring's type and direction use.
                Default(("Type", "Simple"), ("Face", table.StartsWith("SOLID", StringComparison.Ordinal) ? "1" : "Bottom"), ("Dir1Type", "Normal To Face"));
                if (S(c, "Type") == "Link Property") Default(("Axis2Angle", "0")); else Default(("Stiffness", "0"), ("SimpleType", "Tension and Compression"));
                foreach (var k in S(c, "Type") == "Link Property" ? ["Stiffness", "SimpleType"] : new[] { "LinkProp", "Axis2Angle" }) c.Remove(k);
                switch (S(c, "Dir1Type"))
                {
                    case "Normal To Face": Default(("NormalDir", "Inward")); break;
                    case "User Vector":
                        if (S(c, "CoordSys") == "Local") c["CoordSys"] = SdbEdits.SpringLocal;
                        Default(("CoordSys", SdbEdits.SpringLocal), ("VecX", "0"), ("VecY", "0"), ("VecZ", "0")); break;
                }
                if (S(c, "Dir1Type") != "Object Axes") c.Remove("Dir");
                if (S(c, "Dir1Type") != "Normal To Face") c.Remove("NormalDir");
                if (S(c, "Dir1Type") != "User Vector") foreach (var k in new[] { "CoordSys", "VecX", "VecY", "VecZ" }) c.Remove(k);
                break;
        }
        return c;
    }

    /// <summary>Whether a table's Area is an area object. A rebar size, a cable or a frame section has an Area too, which is a size: two bar
    /// sizes of 1 and 4 square inches went with the deleted areas 1 and 4 (2027-01-02).</summary>
    public static bool OfAreas(string table) => table.Contains("AREA", StringComparison.OrdinalIgnoreCase) || table.Contains("SHELL", StringComparison.OrdinalIgnoreCase);

    /// <summary>The Engine's tables as SAP2000 would export them, beside the file's: a field SAP2000's export of a table
    /// never has (CaseType in a combination, SectionType in a section assignment) is the Engine's own, and the rows of an
    /// object the Engine deleted (its design procedure, its overwrites) go with it.</summary>
    static Dictionary<string, List<Dictionary<string, string>>> AsExported(Dictionary<string, List<Dictionary<string, string>>> file, Dictionary<string, List<Dictionary<string, string>>> engine, bool readBack = false)
    {
        // A deleted solid, cable or tendon takes the joints made with it and left with nothing connected, as SAP2000 does (X8d,
        // 2026-12-22, SdbEdits.DeleteSolid; a cable is a line object, SdbEdits.DeleteFrame); the Engine keeps them.
        const string jointTable = "JOINT COORDINATES";
        // A joint in another coordinate system, or in radius and angle, is the same joint at its place in GLOBAL, which is what the record keeps
        // (X, Y, Z); one whose system the model has not is left to be refused by name (Ahmed 2026-12-23).
        Plain(file);
        Plain(engine);
        // SAP2000 before 23 keeps no acceptance criteria with a material: the ones a new material starts with say nothing there (22.1, 2027-01-02).
        const string acceptance = "MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA";
        if (!file.ContainsKey(acceptance) && file.ContainsKey("MATERIAL PROPERTIES 01 - GENERAL") && engine.TryGetValue(acceptance, out var limits))
        {
            bool Start(Dictionary<string, string> r, params double[] of) => new[] { "IOTens", "LSTens", "CPTens", "IOComp", "LSComp", "CPComp" }.Zip(of).All(x => Math.Abs(Math.Abs(D(r, x.First)) - x.Second) < 1e-12);
            limits = [.. limits.Where(r => !Start(r, 0.01, 0.02, 0.05, 0.005, 0.01, 0.02) && !Start(r, 0.01, 0.02, 0.05, 0.003, 0.006, 0.015))];
            if (limits.Count > 0) engine[acceptance] = limits; else engine.Remove(acceptance);
        }
        // A link's or a frame's load says of each of its six parts whether it is there, as SAP2000's export does (C2f).
        foreach (var (table, on6, names) in new[] { ("LINK LOADS - DEFORMATION", "Link", SdbEdits.DeformationNames), ("LINK LOADS - TARGET FORCE", "Link", SdbEdits.TargetForceNames),
            ("FRAME LOADS - DEFORMATION", "Frame", SdbEdits.DeformationNames), ("FRAME LOADS - TARGET FORCE", "Frame", SdbEdits.TargetForceNames) })
            if (engine.TryGetValue(table, out var linkRows))
                engine[table] = [.. linkRows.Select(r =>
                {
                    var c = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [on6] = S(r, on6), ["LoadPat"] = S(r, "LoadPat") };
                    foreach (var k in names)
                    {
                        var on = S(r, "Include" + k) is { Length: > 0 } said ? said.Equals("Yes", StringComparison.OrdinalIgnoreCase) : S(r, k).Length > 0;
                        c["Include" + k] = on ? "Yes" : "No";
                        if (on) c[k] = S(r, k).Length > 0 ? S(r, k) : "0";
                        if (on && table.EndsWith("FORCE", StringComparison.Ordinal)) c["RelLoc" + k] = S(r, "RelLoc" + k).Length > 0 ? S(r, "RelLoc" + k) : "0.5";
                    }
                    return c;
                })];
        // SAP2000 itself ends a general reference line whose last elevation is not at the plan line's end: it writes a short one's last length twice (GR2,
        // GR3) and takes the plan line straight on to a longer one's (GR1, GR6). Those rows are the file's own, not a difference (2026-12-30).
        if (readBack)
            foreach (var table in new[] { "GENERAL REFERENCE LINE 02 - PLAN POINTS", "GENERAL REFERENCE LINE 03 - ELEVATION POINTS" })
                foreach (var made in (file.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, "GRLName")).Select(g => g.ToList()).ToList())
                {
                    if (engine.GetValueOrDefault(table) is not { } all || all.FindLastIndex(r => S(r, "GRLName") == S(made[0], "GRLName")) is not (>= 0 and var last)
                        || all.Count(r => S(r, "GRLName") == S(made[0], "GRLName")) != made.Count - 1) continue;
                    var twice = table.EndsWith("PLAN POINTS", StringComparison.Ordinal) || S(made[^1], "S") == S(made[^2], "S");
                    if (twice) all.Insert(last + 1, new(made[^1], StringComparer.OrdinalIgnoreCase));
                }
        // A joint of the file that only objects now deleted or moved away stood on goes with its support, as SAP2000 takes off a joint made
        // with its objects (pile P02); one drawn on its own (SpecialJt) stays. First for solids, cables and tendons, then for every object:
        // a column, brace or wall standing on a support could not be deleted or moved (68 refused edits, Ahmed 2027-01-01).
        if (!readBack)
        {
            static IEnumerable<string> JointsOf(Dictionary<string, string> r) => r.Where(kv => kv.Key.StartsWith("Joint", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0).Select(kv => kv.Value);
            static HashSet<string> Held(Dictionary<string, List<Dictionary<string, string>>> from) => from.Where(t => t.Key.StartsWith("CONNECTIVITY - ", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).SelectMany(JointsOf).ToHashSet(StringComparer.Ordinal);
            var own = Held(file);
            own.ExceptWith(Held(engine));
            if (own.Count > 0) own.IntersectWith((file.GetValueOrDefault(jointTable) ?? []).Where(r => S(r, "SpecialJt") is "" or "No").Select(r => S(r, "Joint")));
            if (own.Count > 0)
                foreach (var rows in engine.Values)
                    rows.RemoveAll(r => r.TryGetValue("Joint", out var j) && own.Contains(j) || S(r, "ObjectType") == "Joint" && own.Contains(S(r, "ObjectLabel")));
        }
        // The Engine's end offsets row names its fields as the older .s2k does (Offset1, Offset2, RZ); SAP2000 26's export
        // and the .SDB reader say LengthI, LengthJ (button test, Ahmed 2026-12-05), with the rigid zone factor.
        if (engine.TryGetValue("FRAME OFFSET ALONG LENGTH ASSIGNMENTS", out var offs))
            engine["FRAME OFFSET ALONG LENGTH ASSIGNMENTS"] = offs.Select(r =>
            {
                var c = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Frame"] = S(r, "Frame") };
                if (S(r, "Type").Equals("Automatic", StringComparison.OrdinalIgnoreCase)) { c["Type"] = "Automatic"; c["RigidFactor"] = S(r, "RigidFactor") is { Length: > 0 } factor ? factor : "0"; return c; } // no lengths (CK2-insertion, 2026-12-31)
                c["LengthI"] = r.TryGetValue("LengthI", out var li) ? li : S(r, "Offset1") is { Length: > 0 } o1 ? o1 : "0";
                c["LengthJ"] = r.TryGetValue("LengthJ", out var lj) ? lj : S(r, "Offset2") is { Length: > 0 } o2 ? o2 : "0";
                c["RigidFactor"] = r.TryGetValue("RigidFactor", out var rf) ? rf : S(r, "RZ") is { Length: > 0 } rz ? rz : "0";
                return c;
            }).ToList();
        // An insertion point's row says its joint offsets, its mirrors and its stiffness transform only where the frame has them, as the .SDB's reader
        // does (CK2-insertion, 2026-12-31): a mirror set in a file without one had no column here and was dropped without a word.
        if (engine.TryGetValue("FRAME INSERTION POINT ASSIGNMENTS", out var points))
            engine["FRAME INSERTION POINT ASSIGNMENTS"] = points.Select(r =>
            {
                var c = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Frame"] = S(r, "Frame") };
                if (S(r, "CardinalPt") is { Length: > 0 } cardinal) c["CardinalPt"] = cardinal;
                string[] offsets = ["JtOffsetXI", "JtOffsetYI", "JtOffsetZI", "JtOffsetXJ", "JtOffsetYJ", "JtOffsetZJ"];
                var moved = offsets.Any(k => Value(S(r, k)) is not ("" or "0"));
                if (moved)
                {
                    c["CoordSys"] = S(r, "CoordSys") is { Length: > 0 } system ? system : "Local";
                    foreach (var k in offsets) c[k] = S(r, k) is { Length: > 0 } v ? v : "0";
                }
                if (moved || Yes(r, "Mirror2") || Yes(r, "Mirror3") || S(r, "Transform").Equals("No", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var k in new[] { "Mirror2", "Mirror3" }) c[k] = Yes(r, k) ? "Yes" : "No";
                    c["Transform"] = S(r, "Transform").Equals("No", StringComparison.OrdinalIgnoreCase) ? "No" : "Yes";
                }
                return c;
            }).ToList();
        // A user hinge's rows as SAP2000 exports them (P12): the distribution row says only User Defined, and the hinge row
        // has no generated hinge, actual distance or absolute distance (SAP2000's own, or unused at a relative distance).
        foreach (var (t, keep) in new[] { ("FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE", new[] { "Frame", "HgeDistrTyp" }),
            ("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES", new[] { "Frame", "HgeDistrTyp", "AssignProp", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "LenOWType" }) })
            if (engine.TryGetValue(t, out var hr))
                engine[t] = hr.Select(r => t == SdbHingeSpread.Table ? r : HingePlaceAsExported(r)).Select(r => S(r, "HgeDistrTyp") != "User Defined" ? r : r.Where(kv => keep.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)
                    || !(kv.Value is "" or "0" or "No" || kv.Key is "GenHinge" or "ActualRDist" or "ActualDist")).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)).ToList();
        // A frame of no hinges with SAP2000's default distribution has no row (P19e: only another length is exported).
        if (engine.TryGetValue(SdbHingeSpread.Table, out var spread))
        {
            var hinges = HingedFrames(engine);
            engine[SdbHingeSpread.Table] = [.. spread.Where(r => hinges.Contains(S(r, "Frame")) || SdbHingeSpread.Read(r, out _) is not { IsDefault: true })];
        }
        // Hinge overwrites as SAP2000 exports them (HO1 to HO5): a row for each frame with a hinge, the defaults where the Engine gives none, and no
        // value the choices do not use.
        {
            const string t = "FRAME HINGE ASSIGNS 09 - HINGE OVERWRITES";
            var hinged = HingedFrames(engine);
            var given = engine.GetValueOrDefault(t) ?? [];
            // A frame whose last hinge was taken off has none any more.
            var were = (file.GetValueOrDefault(t) ?? []).Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
            given = [.. given.Where(r => hinged.Contains(S(r, "Frame")) || !were.Contains(S(r, "Frame")))];
            engine.Remove(t);
            if (hinged.Count + given.Count > 0)
            {
                var had = given.Select(r => S(r, "Frame")).ToHashSet(StringComparer.Ordinal);
                engine[t] = [.. given.Select(r =>
                {
                    var c = new Dictionary<string, string>(r.Where(kv => kv.Value.Length > 0), StringComparer.OrdinalIgnoreCase);
                    foreach (var (k, v) in HingeOverwriteDefaults(S(r, "Frame"))) c.TryAdd(k, v);
                    if (Yes(c, "AutoDivide")) { c.TryAdd("RelLength", "0.2"); c.TryAdd("UseHngLenOW", "Yes"); } else { c.Remove("RelLength"); c.Remove("UseHngLenOW"); }
                    if (Yes(c, "NoLoadDrop")) c.Remove("LimNegStiff");
                    return c;
                }), .. hinged.Where(f => !had.Contains(f)).Select(HingeOverwriteDefaults)];
            }
        }
        // A design limit-state entry (AUTO COMBINATION OPTION DATA 02) of a load case the Engine no longer has goes with the
        // case, as SAP2000 drops it (SdbEdits.DeleteLoadCase): the Engine kept CPM-WIND's entries, read back from an earlier
        // save, after renaming the pattern CPM-W (P01 define_load_pattern, every-command test 2026-12-06).
        if (engine.TryGetValue("LOAD CASE DEFINITIONS", out var caseRows) && caseRows.Count > 0)
        {
            var cases = caseRows.Select(r => S(r, "Case")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var t in engine.Keys.Where(t => t.StartsWith("AUTO COMBINATION OPTION DATA", StringComparison.OrdinalIgnoreCase)).ToList())
                engine[t] = engine[t].Where(r => !r.TryGetValue("LCName", out var c) || cases.Contains(c)).ToList();
        }
        // SAP2000 26.3 makes a vehicle class of each new vehicle's name holding it at scale 1 (P1, pc-captures/tonight
        // 2026-12-14); the Engine's define_vehicle makes none, so the Engine's side gets it as the file will.
        // A lane made here has no data of its own but its frames, width and offset: SAP2000 gives it the rest (sap-kinds-am L01,
        // P17a, P17e, P23a), and a discretization given here (S02) keeps the other fields at SAP2000's.
        if (engine.TryGetValue("LANE DEFINITION DATA", out var laneRows))
        {
            var place = 0;
            engine["LANE DEFINITION DATA"] = laneRows.GroupBy(r => S(r, "Lane"), StringComparer.Ordinal).SelectMany(g =>
            {
                var rows = g.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)).ToList();
                foreach (var r in rows) if (S(r, "LoadGroup").Length == 0) r["LoadGroup"] = "Default";
                foreach (var (field, value) in new[] { ("DiscAlong", "3"), ("DiscAcross", "3"), ("DiscSpan", "Yes"), ("DiscSpanFac", "4"), ("DiscLane", "Yes"), ("DiscLaneFac", "10"), ("LeftType", "Interior"), ("RightType", "Interior"),
                    ("Color", SdbModel.Colors[SdbEdits.LaneColors[Math.Min(place, SdbEdits.LaneColors.Length - 1)]]) })
                    if (S(rows[0], field).Length == 0) rows[0][field] = value;
                foreach (var field in new[] { "DiscSpan", "DiscLane" }) if (S(rows[0], field) == "No") rows[0].Remove(field + "Fac");
                place++;
                return rows;
            }).ToList();
        }
        VehiclesAsExported(file, engine);
        const string generalTable = "VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL", loadsTable = "VEHICLES 3 - GENERAL VEHICLES 2 - LOADS";
        if (engine.TryGetValue(loadsTable, out var loadRows))
        {
            // A general vehicle as SAP2000 exports it (P2, P17b, S02): no count of its loads, a maximum distance on a variable
            // length only, no axle on the trailing load, and none of the empty trailing load the Engine's plain axles end with.
            engine[loadsTable] = loadRows.Where(r => !(S(r, "LoadType") == "Trailing Load" && S(r, "InterAxle").Length > 0 && D(r, "InterUnif") == 0)).Select(r =>
                r.Where(kv => !(S(r, "LoadType") == "Trailing Load" && kv.Key.Equals("InterAxle", StringComparison.OrdinalIgnoreCase)
                    || S(r, "LoadType") == "Fixed Length" && kv.Key.Equals("InterMaxD", StringComparison.OrdinalIgnoreCase))).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)).ToList();
            engine[generalTable] = (engine.GetValueOrDefault(generalTable) ?? []).Select(r => r.Where(kv => !kv.Key.Equals("NumInter", StringComparison.OrdinalIgnoreCase)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        var vehicleRows = (engine.GetValueOrDefault("VEHICLES 1 - STANDARD VEHICLES") ?? []).Concat(engine.GetValueOrDefault(generalTable) ?? []).ToList();
        if (vehicleRows.Count > 0)
        {
            var classRows = (engine.GetValueOrDefault("VEHICLES 4 - VEHICLE CLASSES") ?? []).ToList();
            var fileClasses = (file.GetValueOrDefault("VEHICLES 4 - VEHICLE CLASSES") ?? []).Select(r => S(r, "VehClass")).ToHashSet(StringComparer.Ordinal);
            var fileVehicles = (file.GetValueOrDefault("VEHICLES 1 - STANDARD VEHICLES") ?? []).Concat(file.GetValueOrDefault(generalTable) ?? []).Select(r => S(r, "VehName")).ToHashSet(StringComparer.Ordinal);
            foreach (var v in vehicleRows.Select(r => S(r, "VehName")))
                if (!classRows.Any(r => S(r, "VehClass") == v) && (!fileVehicles.Contains(v) || fileClasses.Contains(v)))
                    classRows.Add(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["VehClass"] = v, ["VehName"] = v, ["ScaleFactor"] = "1" });
            engine["VEHICLES 4 - VEHICLE CLASSES"] = classRows;
        }
        // A moving case's assignment with no lane left has a row without one, which the file reads back as none.
        foreach (var side in new[] { file, engine }) side.GetValueOrDefault("CASE - MOVING LOAD 2 - LANES LOADED")?.RemoveAll(r => S(r, "Lane").Length == 0);
        // SAP2000 keeps a MultiLane factor for each lane of the model on every moving load case, 1 for a new case (P17c, P17e,
        // P17f, 2026-12-16); the Engine keeps none, so its side gets the file's for a case the file has and 1s for a new one.
        if (!readBack && engine.TryGetValue("LOAD CASE DEFINITIONS", out var defRows) && defRows.Any(r => S(r, "Type").Equals("LinMoving", StringComparison.OrdinalIgnoreCase))
)
        {
            // Those the Engine does say, for some cases or some numbers of lanes, stand; the rest are filled in the same way (2026-12-23).
            var said = engine.GetValueOrDefault("CASE - MOVING LOAD 3 - MULTILANE FACTORS") ?? [];
            var fileFactors = file.GetValueOrDefault("CASE - MOVING LOAD 3 - MULTILANE FACTORS") ?? [];
            var laneCount = (engine.GetValueOrDefault("LANE DEFINITION DATA") ?? []).Select(r => S(r, "Lane")).Distinct(StringComparer.Ordinal).Count();
            var fileLanes = (file.GetValueOrDefault("LANE DEFINITION DATA") ?? []).Select(r => S(r, "Lane")).Distinct(StringComparer.Ordinal).Count();
            var rows = new List<Dictionary<string, string>>();
            foreach (var c in defRows.Where(r => S(r, "Type").Equals("LinMoving", StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "Case")))
            {
                // A case the file has keeps its factors; a lane added after it gives it a factor of 1 for one more lane
                // loaded (P17e, 2026-12-16: CPM-MOVE got 3 -> 1 with CPM-LANE3).
                var had = fileFactors.Where(r => S(r, "Case") == c).ToList();
                // Every lane gone (a new model from a file) leaves no factor (13-new, 2026-12-31), and a lane deleted takes one with it (P17b; 2027-01-02).
                for (var k = 1; k <= Math.Max(laneCount, had.Count - Math.Max(0, fileLanes - laneCount)); k++)
                    rows.Add(new(said.Where(r => S(r, "Case") == c).Concat(had).FirstOrDefault(r => D(r, "NumberLanes") == k)
                        ?? new() { ["Case"] = c, ["NumberLanes"] = k.ToString(CultureInfo.InvariantCulture), ["ScaleFactor"] = "1" }, StringComparer.OrdinalIgnoreCase));
            }
            engine["CASE - MOVING LOAD 3 - MULTILANE FACTORS"] = rows;
        }
        // A frame load the Engine keeps as a row (projected, or in another system) has relative distances and the form's word for its
        // direction; the file gives the distance along the frame too, and says Grav Proj for the projected gravity one.
        foreach (var table in new[] { "FRAME LOADS - DISTRIBUTED", "FRAME LOADS - POINT", "AREA LOADS - UNIFORM", "AREA LOADS - UNIFORM TO FRAME" })
            foreach (var r in engine.GetValueOrDefault(table) ?? [])
            {
                if (S(r, "Dir").ToUpperInvariant() is "GRAVITY PROJECTED" or "GRAVITY PROJ") r["Dir"] = "Grav Proj";
                else if (table == "FRAME LOADS - DISTRIBUTED" && S(r, "Dir") is [_, .. " Projected"] whole) r["Dir"] = whole[..1] + " Proj";
                else if (table == "FRAME LOADS - POINT" && S(r, "Dir") is [_, .. " Proj"] projected) r["Dir"] = projected[..1] + " Projected";
                static string Bare(Dictionary<string, string> x) => string.Join(";", x.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID" && !kv.Key.StartsWith("AbsDist", StringComparison.OrdinalIgnoreCase)).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key.ToUpperInvariant() + "=" + Value(kv.Value).ToUpperInvariant()));
                // The distances a load by relative ones shows in length are worked out from those.
                if (table.StartsWith("FRAME", StringComparison.Ordinal) && (S(r, "DistType").StartsWith("Rel", StringComparison.OrdinalIgnoreCase) || !r.Keys.Any(k => k.StartsWith("AbsDist", StringComparison.OrdinalIgnoreCase))) && file.GetValueOrDefault(table)?.Where(x => S(x, "Frame") == S(r, "Frame") && S(x, "LoadPat") == S(r, "LoadPat")).FirstOrDefault(x => Bare(x) == Bare(r)) is { } same)
                    foreach (var (k, v) in same.Where(kv => kv.Key.StartsWith("AbsDist", StringComparison.OrdinalIgnoreCase)).ToList()) r[k] = v;
            }
        // A design section cut as SAP2000 exports it (P15f): its design angle and element side Positive, no analysis angles;
        // a cut at the default place gives no user location.
        if (engine.TryGetValue("SECTION CUTS 1 - GENERAL", out var cutRows))
            engine["SECTION CUTS 1 - GENERAL"] = cutRows.Select(r =>
            {
                var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
                if (S(c, "ResultType").Equals("Design", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var k in new[] { "AngleA", "AngleB", "AngleC" }) if (Value(S(c, k)) is "0" or "") c.Remove(k);
                    if (!c.ContainsKey("DesignAngle")) c["DesignAngle"] = "0";
                }
                // Nought angles and the place of a cut at its default one are what the file leaves out.
                foreach (var k in new[] { "AngleA", "AngleB", "AngleC" }) if (Value(S(c, k)) is "0" or "") c.Remove(k);
                if (!c.ContainsKey("DefaultLoc") || Yes(c, "DefaultLoc")) foreach (var k in new[] { "GlobalX", "GlobalY", "GlobalZ" }) c.Remove(k);
                // A user location with a coordinate left out is at 0 there.
                else foreach (var k in new[] { "GlobalX", "GlobalY", "GlobalZ" }) if (S(c, k).Length == 0) c[k] = "0";
                // SAP2000 26.3 has no such column here: advanced axes are the cut's row in Section Cuts 2 (S11 SC-ADV).
                c.Remove("AdvanceAxes");
                // The side of a design cut and of one by quadrilaterals, in the program's words (V3: Top is Positive, Bottom Negative).
                if (S(c, "ResultType").Equals("Design", StringComparison.OrdinalIgnoreCase) || S(c, "DefinedBy").StartsWith("Quad", StringComparison.OrdinalIgnoreCase))
                    c["ElemSide"] = S(c, "ElemSide").ToUpperInvariant() switch { "" or "TOP" or "POSITIVE" => "Positive", "BOTTOM" or "NEGATIVE" => "Negative", _ => S(c, "ElemSide") };
                return c;
            }).ToList();
        // SAP2000's joint pattern Default is in every model and is never deleted: a model the Engine took from other tables
        // (import_tables_excel on P01, every-command test 2026-12-06) has no joint pattern table, which read as deleting it.
        if ((file.GetValueOrDefault("JOINT PATTERN DEFINITIONS") ?? []).FirstOrDefault(r => S(r, "Pattern").Equals("Default", StringComparison.OrdinalIgnoreCase)) is { } dflt
            && !(engine.GetValueOrDefault("JOINT PATTERN DEFINITIONS") ?? []).Any(r => S(r, "Pattern").Equals("Default", StringComparison.OrdinalIgnoreCase)))
            engine["JOINT PATTERN DEFINITIONS"] = [new Dictionary<string, string>(dflt, StringComparer.OrdinalIgnoreCase), .. engine.GetValueOrDefault("JOINT PATTERN DEFINITIONS") ?? []];
        // SAP2000 keeps AllVisible and the bubble size on whichever grid line is first: deleting the first line (CPM-G on
        // P01, define_grids, every-command test 2026-12-06) moves them to the next, which the Engine's kept row lacks.
        // They are the grid system's, so on both sides they sit on the first row, with the Engine's value or the file's.
        if (engine.TryGetValue("GRID LINES", out var lines) && lines.Count > 0)
        {
            engine["GRID LINES"] = [.. lines.GroupBy(r => S(r, "CoordSys"), StringComparer.OrdinalIgnoreCase).SelectMany(system =>
            {
                var own = system.ToList();
                var fileFirst = (file.GetValueOrDefault("GRID LINES") ?? []).FirstOrDefault(r => S(r, "CoordSys").Equals(system.Key, StringComparison.OrdinalIgnoreCase)) ?? [];
                foreach (var k in new[] { "AllVisible", "BubbleSize" })
                {
                    var v = own.Select(r => r.GetValueOrDefault(k)).FirstOrDefault(x => x is not null) ?? fileFirst.GetValueOrDefault(k);
                    own = own.Select(r => r.ContainsKey(k) ? r.Where(kv => kv.Key != k).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase) : r).ToList();
                    if (v is not null) own[0] = new Dictionary<string, string>(own[0], StringComparer.OrdinalIgnoreCase) { [k] = v };
                }
                return own;
            })];
        }
        // A frame the file gives a centroid insertion row (Model-B frame 41: it has an offsets record) keeps that row beside
        // the Engine's new one when the Engine sets a cardinal point (the merge keeps the file's row the Engine never
        // wrote): one row per frame, the one that says something (button test, 2026-12-05).
        foreach (var table in new[] { "FRAME INSERTION POINT ASSIGNMENTS", "FRAME OFFSET ALONG LENGTH ASSIGNMENTS" })
            if (engine.TryGetValue(table, out var per))
                engine[table] = per.GroupBy(r => S(r, "Frame")).Select(g => g.LastOrDefault(r => !Plain(table, r)) ?? g.Last()).ToList();
        // The rows of a frame or area the Engine deleted that the Engine never writes itself (its design procedure, its
        // design overwrites) stay on the Engine's side from the file it was opened from; they go with the object
        // (button test, delete_objects, 2026-12-05).
        foreach (var (connectivity, key) in new[] { ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area") })
        {
            if (!engine.TryGetValue(connectivity, out var objects)) continue;
            var alive = objects.Select(r => S(r, key)).ToHashSet(StringComparer.Ordinal);
            // SAP2000 keys some cable and tendon tables by Frame too (Cable/Tendon=Yes: local axes, limits, temperatures,
            // loads; SapOtherObjects.ByFrame): those rows are a live cable's or tendon's, not a deleted frame's. Taken as a
            // frame's, a new tendon's Local Axis Rotation went unwritten while the save said Saved (Draw Tendon on Model-B,
            // cloud .SDB run 2026-12-17).
            if (key == "Frame")
                foreach (var (other, otherKey) in new[] { ("CONNECTIVITY - CABLE", "Cable"), ("CONNECTIVITY - TENDON", "Tendon") })
                    alive.UnionWith((engine.GetValueOrDefault(other) ?? []).Select(r => S(r, otherKey)));
            foreach (var table in engine.Keys.Where(t => !t.Equals(connectivity, StringComparison.OrdinalIgnoreCase)
                && (key == "Frame" || OfAreas(t))).ToList())
                if (engine[table].Any(r => r.Keys.FirstOrDefault() is { } first && first.Equals(key, StringComparison.OrdinalIgnoreCase) && !alive.Contains(r[first])))
                    engine[table] = engine[table].Where(r => !(r.Keys.FirstOrDefault() is { } first && first.Equals(key, StringComparison.OrdinalIgnoreCase) && !alive.Contains(r[first]))).ToList();
        }
        // An area section the Engine renamed or deleted takes its design and time-dependent rows with it, as SAP2000 keeps
        // them inside the section (define_shell_type was, every-option test 2026-12-15: the old name's row stayed).
        if (engine.TryGetValue("AREA SECTION PROPERTIES", out var areaSections) && areaSections.Count > 0)
        {
            var names = areaSections.Select(r => S(r, "Section")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var table in new[] { "AREA SECTION PROPERTY DESIGN PARAMETERS", "AREA SECTION PROPERTY - TIME DEPENDENT" })
                if (engine.TryGetValue(table, out var per)) engine[table] = per.Where(r => names.Contains(S(r, "Section"))).ToList();
        }
        // SAP2000 has a design row for every shell section: None and Default where the Engine's form leaves a word out, and covers only
        // for the layers the section has (form Concrete Shell Section Design Parameters; 2026-12-30: a section put back to Default was
        // refused as "left out", and its row taken away).
        const string shellDesign = "AREA SECTION PROPERTY DESIGN PARAMETERS";
        foreach (var had in file.GetValueOrDefault(shellDesign) ?? [])
        {
            if (!(engine.GetValueOrDefault("AREA SECTION PROPERTIES") ?? []).Any(r => S(r, "Section") == S(had, "Section"))) continue;
            if (!engine.TryGetValue(shellDesign, out var rows)) engine[shellDesign] = rows = [];
            var at = rows.FindIndex(r => S(r, "Section") == S(had, "Section"));
            var row = at < 0 ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Section"] = S(had, "Section") } : new(rows[at], StringComparer.OrdinalIgnoreCase);
            foreach (var (field, word) in new[] { ("RebarMat", "None"), ("RebarOpt", "Default") }) if (S(row, field).Length == 0) row[field] = word;
            var layers = S(row, "RebarOpt").Equals("One Layer", StringComparison.OrdinalIgnoreCase) ? 1 : S(row, "RebarOpt").Equals("Two Layers", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
            foreach (var (cover, from) in new[] { ("CoverTop1", 1), ("CoverTop2", 1), ("CoverBot1", 2), ("CoverBot2", 2) })
                if (layers < from) row.Remove(cover);
                else if (S(row, cover).Length == 0) row[cover] = "0";
            if (at < 0) rows.Add(row); else rows[at] = row;
        }
        // A frame section the Engine deleted takes its concrete column or beam rebar row with it, as SAP2000 deletes it
        // (every-command test 2026-12-06, delete_definition).
        if (engine.TryGetValue("FRAME SECTION PROPERTIES 01 - GENERAL", out var general))
        {
            var sectionsNow = general.Select(r => S(r, "SectionName")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var table in engine.Keys.Where(t => t.StartsWith("FRAME SECTION PROPERTIES 0", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("FRAME SECTION PROPERTIES 01", StringComparison.OrdinalIgnoreCase)).ToList())
                engine[table] = engine[table].Where(r => !r.ContainsKey("SectionName") || sectionsNow.Contains(S(r, "SectionName"))).ToList();
            // A frame the Engine gives an auto select list has the list and its Median section by area, as SAP2000 exports it (Z6a B1).
            const string autoTable = "FRAME SECTION PROPERTIES 04 - AUTO SELECT", assigned = "FRAME SECTION ASSIGNMENTS";
            if (engine.TryGetValue(autoTable, out var autos) && engine.TryGetValue(assigned, out var frames))
            {
                engine[autoTable] = autos = autos.Where(r => sectionsNow.Contains(S(r, "ListName"))).ToList();
                double Area(string n) => general.Find(r => S(r, "SectionName") == n) is { } g && S(g, "Area").Length > 0 ? D(g, "Area") : 0;
                var medians = autos.GroupBy(r => S(r, "ListName"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(r => S(r, "SectionName")).OrderBy(Area).ElementAt((g.Count() - 1) / 2), StringComparer.Ordinal);
                engine[assigned] = [.. frames.Select(r => medians.TryGetValue(S(r, "AnalSect"), out var median)
                    ? new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["AutoSelect"] = S(r, "AnalSect"), ["AnalSect"] = median } : r)];
            }
        }
        var gone = new HashSet<(string, string)>();
        foreach (var (table, key) in new[] { ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area"), ("JOINT COORDINATES", "Joint") })
        {
            var kept = (engine.GetValueOrDefault(table) ?? []).Select(r => S(r, key)).ToHashSet(StringComparer.Ordinal);
            foreach (var r in file.GetValueOrDefault(table) ?? []) if (!kept.Contains(S(r, key))) gone.Add((key, S(r, key)));
        }
        // What SAP2000 gives a cable section and a cable of itself (sap-kinds-am C01-C04, 2026-12-06): the section's colour
        // and modifiers; the cable's tensions, sags and undeformed length, which it works out again on opening the file
        // (cable-check X1, X2); its output stations when none were set.
        foreach (var (table, key) in new[] { ("CABLE SECTION DEFINITIONS", "CableSect"), ("TENDON SECTION DEFINITIONS", "TendonSect"), ("CABLE SHAPE DATA", "Cable"), ("CABLE OUTPUT STATION ASSIGNMENTS", "Cable"), ("SOLID PROPERTY DEFINITIONS", "SolidProp") })
            if (engine.TryGetValue(table, out var mine) && file.TryGetValue(table, out var theirs))
                foreach (var r in mine)
                    if (theirs.Find(x => S(x, key) == S(r, key)) is { } had)
                        foreach (var (k, v) in had)
                            if (!r.ContainsKey(k) && (k != "Notes" || !table.StartsWith("SOLID", StringComparison.Ordinal)) && k is not ("CableType" or "NumSegs" or "SagMax" or "Material" or "Area" or "StationType" or "MinNumSta")) r[k] = v;
                            // The values SAP2000 works out from the one a cable's type is given by: the file's, once the type matches.
                            else if (table == "CABLE SHAPE DATA" && S(had, "CableType").Equals(S(r, "CableType"), StringComparison.OrdinalIgnoreCase)
                                && k is "TensionI" or "TensionJ" or "TensionHorz" or "SagMax" or "SagLow" or "UnDefLength" or "UnDefRelLen" && (S(r, "CableType").StartsWith("Minimum", StringComparison.OrdinalIgnoreCase) || !k.Equals(CableField(S(r, "CableType")), StringComparison.OrdinalIgnoreCase))) r[k] = v;
        // A cable drawn with no shape set gets SAP2000's own: the Engine writes it as Undeformed Length at its chord, and the
        // file then holds the tensions and sags worked out from it (every-option test 2026-12-15: 16 cable options failed
        // the read-back on the drawn cable before their own change).
        if (engine.TryGetValue("CONNECTIVITY - CABLE", out var drawn) && file.TryGetValue("CABLE SHAPE DATA", out var fileShapes))
        {
            var shapes = engine.TryGetValue("CABLE SHAPE DATA", out var sh) ? sh : engine["CABLE SHAPE DATA"] = [];
            foreach (var c in drawn)
                if (!shapes.Exists(x => S(x, "Cable") == S(c, "Cable")) && fileShapes.Find(x => S(x, "Cable") == S(c, "Cable")) is { } given) shapes.Add(new(given, StringComparer.OrdinalIgnoreCase));
        }
        if (engine.TryGetValue("CONNECTIVITY - CABLE", out var cables) && file.TryGetValue("CABLE OUTPUT STATION ASSIGNMENTS", out var fileStations))
        {
            var stations = engine.TryGetValue("CABLE OUTPUT STATION ASSIGNMENTS", out var st) ? st : engine["CABLE OUTPUT STATION ASSIGNMENTS"] = [];
            foreach (var c in cables)
                if (!stations.Exists(x => S(x, "Cable") == S(c, "Cable")) && fileStations.Find(x => S(x, "Cable") == S(c, "Cable")) is { } given) stations.Add(new(given, StringComparer.OrdinalIgnoreCase));
        }
        LinksAsExported(file, engine);
        CasesAsExported(file, engine);
        WindsAsExported(engine);
        AreaAssignsAsExported(engine);
        TendonTablesAsExported(engine);
        KeptCasesAsExported(engine);
        CodedFunctionsAsExported(file, engine, readBack);
        // A colour form put back to the program's default (set_program_form with an empty Darkness): SAP2000's is 0.5, in every
        // file it saved here, for the screen and the printers alike.
        foreach (var r in engine.GetValueOrDefault("OPTIONS - COLORS - DISPLAY") ?? [])
            if (S(r, "Darkness").Length == 0 && r.ContainsKey("DeviceType")) r["Darkness"] = "0.5";
        // Moving Load Case Results Saved says a correspondence only when it is ticked: the form's No was a difference, and one ticked
        // beside a row of the file without it was dropped without a word (every form's OK, 2026-12-30).
        foreach (var r in engine.GetValueOrDefault("BRIDGE RESPONSE") ?? [])
            foreach (var key in SdbEdits.MovingResultCorrespondence.Select(p => p.Field).Append("Correspond"))
                if (S(r, key).Equals("No", StringComparison.OrdinalIgnoreCase)) r.Remove(key);
        // The analysis options SAP2000 says only where they are in use (SdbModel.AnalysisOptions), at what it starts them with where none is typed.
        foreach (var r in engine.GetValueOrDefault("ANALYSIS OPTIONS") ?? [])
        {
            void Used(bool use, string key, string first) { if (!use) r.Remove(key); else if (S(r, key).Length == 0) r[key] = first; }
            if (S(r, "SolverProc").Equals("Separate Process", StringComparison.OrdinalIgnoreCase)) r["SolverProc"] = "Analysis Process"; // the form's word; the table's is the other (Q07, 2026-12-31)
            Used(S(r, "SolverProc") == "Analysis Process", "NumParallel", "1");
            Used(S(r, "HingeOpt") == "As Links", "HingeLnkOpt", "Tangent Stiffness");
            Used(S(r, "HingeLnkOpt") == "Mixed", "LinkF0", "0");
        }
        var o = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in engine)
        {
            // A history, spectrum or buckling case's rows are already as SAP2000 exports them (CasesAsExported): every other field stays, to be written or refused.
            var fields = !table.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase) && !CaseSettingTables.Contains(table) && !TimedLoadTables.Contains(table) && !WholeCaseTable(table) && file.TryGetValue(table, out var f) && f.Count > 0 ? f.SelectMany(r => r.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            // Fields SAP2000's export has only when a row uses them: a mass source from loads names its patterns and factors
            // (SdbModel.MassSource, x032), which a file whose mass sources take no loads has not got. Dropping them took the
            // Engine's patterns away and the change was not written (define_mass_source, 0.4.115 every-command test).
            if (fields is not null && OnlyWhenUsed.TryGetValue(table, out var extra)) fields.UnionWith(extra);
            // An area of more corners than any in the file: every corner has its column (a rounded floor lost its sixth, 2027-01-01).
            if (fields is not null && table.Equals("CONNECTIVITY - AREA", StringComparison.OrdinalIgnoreCase)) fields.UnionWith(rows.SelectMany(r => r.Keys).Where(k => JointField().IsMatch(k)));
            // A design overwrite SAP2000 leaves out of its rows until it is set (concrete torsion): set on a frame that has a record already, it was dropped
            // here without a word (DR.sdb, 2026-12-30).
            if (fields is not null && table.StartsWith("OVERWRITES - ", StringComparison.OrdinalIgnoreCase) && SapDesign.Of(table) is { } own)
                foreach (var item in SapDesign.Items(own.Kind, 'O', own.Code))
                    if (rows.Exists(r => Value(S(r, item.Name)) is { Length: > 0 } v && v != "0" && !v.StartsWith("Prog", StringComparison.OrdinalIgnoreCase))) fields.Add(item.Name);
            // A file whose items have no note has no Notes column: the first one typed was dropped here (single changes test on Model-B, 2026-12-23).
            if (fields is not null && WithNotes.Any(x => x.Table.Equals(table, StringComparison.OrdinalIgnoreCase)) && rows.Exists(r => S(r, "Notes").Length > 0)) fields.Add("Notes");
            // The same for a combination's notes, and for the ones SAP2000 writes on a code combination (R1-auto.sdb, 2026-12-31).
            if (fields is not null && table.Equals("COMBINATION DEFINITIONS", StringComparison.OrdinalIgnoreCase) && rows.Exists(r => S(r, "Notes").Length > 0)) fields.Add("Notes");
            // A seismic code's row has a field only when its options use it (S04's S1 beside S03's row without one).
            if (fields is not null && (table.StartsWith("AUTO SEISMIC - ", StringComparison.OrdinalIgnoreCase) || table.StartsWith("AUTO WIND - ", StringComparison.OrdinalIgnoreCase))) fields.UnionWith(rows.SelectMany(r => r.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key)));
            if (fields is not null && SapFunctionRecords.Of(table) is not null) fields.UnionWith(rows.SelectMany(r => r.Keys));
            // A hinge's scale factors are in its row only when it does not use the yield values (X3a and X3b beside S14b, 2026-12-22): dropped, the change was written as 1.
            if (fields is not null && table.StartsWith("HINGES DEF ", StringComparison.OrdinalIgnoreCase)) fields.UnionWith(rows.SelectMany(r => r.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key)));
            // An advanced axes row has only the fields its choices use: the first vector of the user's own, or the first two joints, in the
            // file's table lost their numbers here and were written as 0, 0, 0 (link form check 2026-12-23).
            if (fields is not null && table.ToUpperInvariant() is "FRAME LOCAL AXES ASSIGNMENTS 2 - ADVANCED" or "AREA LOCAL AXES ASSIGNMENTS 2 - ADVANCED" or "LINK LOCAL AXES ASSIGNMENTS 2 - ADVANCED" or SdbEdits.SolidAxes2Table) fields = null;
            // So are a frame's insertion point and end offsets, by the rules above.
            if (table.ToUpperInvariant() is "FRAME INSERTION POINT ASSIGNMENTS" or "FRAME OFFSET ALONG LENGTH ASSIGNMENTS") fields = null;
            // A temperature load's value is in a column of its type: on a model whose every one is a plain temperature, a gradient lost its value
            // here and the save was refused (the 0.5.2 test on s5.sdb, 2027-01-01).
            if (table.ToUpperInvariant() is "FRAME LOADS - TEMPERATURE" or "AREA LOADS - TEMPERATURE") fields = null;
            // The same for a spring of another type or direction than the file's have (its Dir, LinkProp or vector was dropped and the save refused), and
            // for any other value of an object's own table the file's rows leave out (one-file test, 2027-01-02).
            if (table.EndsWith(" SPRING ASSIGNMENTS", StringComparison.OrdinalIgnoreCase) || table.ToUpperInvariant() is "AREA EDGE RELEASE ASSIGNMENTS" or CurveTable) fields = null;
            if (fields is not null && ObjectFields.TryGetValue(table, out var known)) fields.UnionWith(rows.SelectMany(r => r.Where(kv => known.Contains(kv.Key) && Value(kv.Value) is not ("" or "0" or "No" or "NO")).Select(kv => kv.Key)));
            // Force limits, the loads of cables and tendons and a frame's hinges are already as SAP2000 exports them, with the fields their choices use:
            // a file with no tension limit on any tendon has no Tension column (TQ2D).
            // An automatic hinge too: one with a typed ratio on a model whose other hinge has none was refused, its ratio dropped here (NPQ8 A1, 2026-12-31).
            if (fields is not null && (OwnColumns(table) || table.Equals("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES", StringComparison.OrdinalIgnoreCase)
                || SdbAutoHinge.Tables.Contains(table, StringComparer.OrdinalIgnoreCase))) fields = null;
            if (fields is not null && table.Equals(SdbHingeSpread.Table, StringComparison.OrdinalIgnoreCase)) fields.UnionWith(rows.Where(r => S(r, "HgeDistrTyp") != "User Defined").SelectMany(r => r.Keys));
            // A cable's added weight, projected load and geometry switches are not in an export whose cables have none: kept
            // when set, so a cable given one is refused by name rather than written without it (every-option test 2026-12-15).
            var used = table.Equals("CABLE SHAPE DATA", StringComparison.OrdinalIgnoreCase) ? new[] { "AddedWt", "ProjLoad", "UseDefGeom", "UseFrames" } : [];
            o[table] = rows.Where(r => !r.Any(kv => gone.Contains((kv.Key, kv.Value)) && (kv.Key != "Area" || OfAreas(table))))
                .Select(r => fields is null ? r : r.Where(kv => (fields.Contains(kv.Key) && !(used.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && Value(kv.Value) is "" or "0" or "No" or "NO")) || SectionSize(table, r, kv.Key) || ColdFormedSize(table, r, kv.Key) || used.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && Value(kv.Value) is not ("" or "0" or "No" or "NO"))
                    .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        // A new object's level shows in the Engine as a group of the level's name; a group neither the file nor the Engine
        // defines is not a group in SAP2000 (button test on the pile model, 2026-12-05: group Z2).
        var groupNames = (o.GetValueOrDefault("GROUPS 1 - DEFINITIONS") ?? []).Concat(file.GetValueOrDefault("GROUPS 1 - DEFINITIONS") ?? []).Select(r => S(r, "GroupName")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (o.TryGetValue("GROUPS 2 - ASSIGNMENTS", out var members)) members.RemoveAll(r => !groupNames.Contains(S(r, "GroupName")));
        // A combination the Engine deleted is taken out of the others too, as SAP2000 does; the header fields (type, design
        // flags) then ride on the combination's next row (button test Model-B, deleting Total Dead).
        if (readBack && o.TryGetValue("COMBINATION DEFINITIONS", out var combos))
        {
            var valid = combos.Select(r => S(r, "ComboName")).Concat((o.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? []).Select(r => S(r, "Case"))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var deleted = combos.Select(r => S(r, "CaseName")).Where(n => n.Length > 0 && !valid.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (deleted.Count > 0 && o.ContainsKey("LOAD CASE DEFINITIONS"))
            {
                var kept = new List<Dictionary<string, string>>();
                foreach (var g in combos.GroupBy(r => S(r, "ComboName")))
                {
                    var rows = g.ToList();
                    var header = rows[0].Where(kv => kv.Key is not ("ComboName" or "CaseName" or "ScaleFactor" or "GUID")).ToList();
                    rows = rows.Where(r => !deleted.Contains(S(r, "CaseName"))).Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (rows.Count > 0 && header.Count > 0) foreach (var (k, v) in header) rows[0][k] = v;
                    kept.AddRange(rows);
                }
                o["COMBINATION DEFINITIONS"] = kept;
            }
        }
        // SAP2000 exports a response spectrum's damping on its first row only.
        foreach (var g in (o.GetValueOrDefault("FUNCTION - RESPONSE SPECTRUM - USER") ?? []).GroupBy(r => S(r, "Name")))
            foreach (var r in g.Skip(1)) r.Remove("FuncDamp");
        // The file's own mass sources the Engine does not hold, and SAP2000's SpecialJt flag, are the file's.
        var massNames = (o.GetValueOrDefault("MASS SOURCE") ?? []).Select(r => S(r, "MassSource")).ToHashSet(StringComparer.Ordinal);
        if (o.ContainsKey("MASS SOURCE") || file.ContainsKey("MASS SOURCE"))
        {
            var list = o.GetValueOrDefault("MASS SOURCE") ?? (o["MASS SOURCE"] = []);
            var engineDefault = list.Any(r => Yes(r, "IsDefault"));
            list.AddRange((file.GetValueOrDefault("MASS SOURCE") ?? []).Where(r => !massNames.Contains(S(r, "MassSource")))
                .Select(r => engineDefault && r.ContainsKey("IsDefault") ? new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["IsDefault"] = "No" } : r));
        }
        var special = (file.GetValueOrDefault("JOINT COORDINATES") ?? []).Where(r => r.ContainsKey("SpecialJt")).ToDictionary(r => S(r, "Joint"), r => S(r, "SpecialJt"), StringComparer.Ordinal);
        foreach (var r in o.GetValueOrDefault("JOINT COORDINATES") ?? []) if (special.TryGetValue(S(r, "Joint"), out var sj)) r["SpecialJt"] = sj;
        return o;
    }

    /// <summary>The rows only in one of two sets of tables, as "only in the file" / "only in the Engine". Rows of the load
    /// case tables that name a pattern added by the Engine are SAP2000's own (a new pattern brings its linear static case).</summary>
    /// <summary>The rows of a section, case or other definition the Engine added, as SAP2000 saved them: SAP2000 fills in
    /// the fields and companion rows the Engine does not hold (a new rectangle's concrete column row and time-dependent row,
    /// a new modal case's design options) with its own defaults. Every value the Engine does give must be the same in the
    /// file, so nothing of the Engine's is lost (button test, Ahmed 2026-12-05).</summary>
    /// <summary>The diaphragm constraints the file has not got.</summary>
    static HashSet<string> NewDiaphragms(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string table = "CONSTRAINT DEFINITIONS - DIAPHRAGM";
        return (now.GetValueOrDefault(table) ?? []).Select(r => S(r, "Name")).Except((was.GetValueOrDefault(table) ?? []).Select(r => S(r, "Name"))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The Engine's row of a new pipe, tube, channel, tee or angle with the properties its record is written with
    /// (<see cref="ShapedFields"/>, SAP2000's own); the Engine's model keeps the textbook values.</summary>
    static Dictionary<string, string>? SteelWorkedOut(Dictionary<string, string> r)
    {
        if (S(r, "Shape") is not ("Pipe" or "Box/Tube" or "Channel" or "Tee" or "Angle" or "Double Angle" or "Double Channel") || ShapeCode(S(r, "Shape")) is not { } code || ShapedFields(code, r) is not { } f) return null;
        var row = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, field) in ColdFormedValues) if (row.ContainsKey(k) && f.TryGetValue(field, out var v)) row[k] = N(v);
        return row;
    }

    /// <summary>
    /// A steel I, channel, tee, angle, pair of them, tube or pipe given other sizes has every value SAP2000 26.3 works out from the new ones (<see cref="ShapedFields"/>), as a new section
    /// of those sizes has. Until 2026-12-31 a resized channel, tee or angle kept its old warping constant, centre of gravity and shear centre in the .sdb, with textbook shear areas
    /// and torsion constant. The rows get the values; the record's fields that SAP2000's table has no column for (the centre's place, the principal moments, the notional size) are steps of their own.
    /// </summary>
    public static List<(string What, Action<SdbEdits>? Step, string? Refusal)> Resized(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string table = "FRAME SECTION PROPERTIES 01 - GENERAL";
        var steps = new List<(string, Action<SdbEdits>?, string?)>();
        var before = (was.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, "SectionName"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var r in now.GetValueOrDefault(table) ?? [])
        {
            var name = S(r, "SectionName");
            if (!before.TryGetValue(name, out var had) || S(had, "Shape") != S(r, "Shape") || S(r, "FromFile").Equals("Yes", StringComparison.OrdinalIgnoreCase) || S(had, "FromFile").Equals("Yes", StringComparison.OrdinalIgnoreCase)
                || ShapeCode(S(r, "Shape")) is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 11) || Value(S(had, "FilletRadius")) != Value(S(r, "FilletRadius"))
                || !new[] { "t3", "t2", "tf", "tw", "t2b", "tfb", "dis" }.Any(k => Value(S(had, k)) != Value(S(r, k))) || ShapedFields(ShapeCode(S(r, "Shape"))!.Value, r) is not { } f) continue;
            foreach (var (k, field) in ColdFormedValues) if (had.ContainsKey(k)) r[k] = N(f.GetValueOrDefault(field));
            steps.Add(($"frame section {name}'s own values", e => e.SetShapedFields(name, f), null));
        }
        return steps;
    }

    static readonly (string Table, string Key, string List, string What)[] WithNotes =
    [
        ("MATERIAL PROPERTIES 01 - GENERAL", "Material", "Materials", "material"), ("FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName", "FrameSections", "frame section"),
        ("AREA SECTION PROPERTIES", "Section", "ShellSections", "area section"), ("LINK PROPERTY DEFINITIONS 01 - GENERAL", "Link", "LinkProperties", "link property"),
        ("LOAD PATTERN DEFINITIONS", "LoadPat", "LoadPatterns", "load pattern"), ("LOAD CASE DEFINITIONS", "Case", "LoadCases", "load case"),
        ("TENDON SECTION DEFINITIONS", "TendonSect", "TendonSections", "tendon section"), ("CABLE SECTION DEFINITIONS", "CableSect", "CableSections", "cable section"),
        ("SOLID PROPERTY DEFINITIONS", "SolidProp", "SolidProperties", "solid property"),
        ("LINK FREQUENCY DEPENDENT PROPERTIES 01 - GENERAL", "Link", "FDLinkProperties", "frequency dependent link property"),
    ];

    /// <summary>The notes typed on what the file has. Rows are compared without their notes (<see cref="Row"/>), so a note changed alone was left
    /// out with no word (single changes test, 2026-12-23). The file's rows are the Engine's own as it opened the file, so a note they had that is
    /// gone was cleared, and is cleared in the file too.</summary>
    static IEnumerable<(string, Action<SdbEdits>)> NotesTyped(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        foreach (var (table, key, list, what) in WithNotes)
        {
            var had = (was.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, key)).ToDictionary(g => g.Key, g => S(g.First(), "Notes"), StringComparer.Ordinal);
            // One renamed in the same save had its note under the old name.
            foreach (var (old, name) in SameGuid(was, now, table, key)) had[name] = had[old];
            foreach (var r in (now.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, key)).Select(g => g.First()))
                if (S(r, "Notes") is var note && note != (had.GetValueOrDefault(S(r, key)) ?? ""))
                    yield return ($"{what} {S(r, key)}'s notes", e => e.SetNotes(list, what, S(r, key), note));
        }
    }

    /// <summary>The load cases of the file the Engine gives another type.</summary>
    static List<(string Name, string Was, string To)> Retyped(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        const string cases = "LOAD CASE DEFINITIONS";
        var had = (was.GetValueOrDefault(cases) ?? []).GroupBy(r => S(r, "Case")).ToDictionary(g => g.Key, g => S(g.First(), "Type"), StringComparer.Ordinal);
        return [.. (now.GetValueOrDefault(cases) ?? []).Where(r => had.TryGetValue(S(r, "Case"), out var type) && type.Length > 0 && S(r, "Type").Length > 0 && !type.Equals(S(r, "Type"), StringComparison.OrdinalIgnoreCase)).Select(r => (S(r, "Case"), had[S(r, "Case")], S(r, "Type")))];
    }

    static Dictionary<string, List<Dictionary<string, string>>> NewAsSaved(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> back, Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        // A new frame or area gets SAP2000's own default rows too (design procedure, auto mesh, load transfer: button test
        // add_beams, add_walls on the pile model): keyed by the object where no definition key comes first.
        // A solid property is keyed by its own name before its material: a new one of a material the file has gets
        // SAP2000's colour Green (define_table_rows CPM-SOLID on P01 and Model-B, 0.4.113 SAP2000 report bug 2, Ehab 2026-12-07).
        string[] keys = ["RebarID", "SectionName", "Section", "Case", "Name", "SolidProp", "CableSect", "TendonSect", "Material", "MassSource", "Link", "Frame", "Area"];
        string? KeyOf(Dictionary<string, string> r) => keys.FirstOrDefault(r.ContainsKey);
        // A section's or a rebar size's area is a number, not the area 1 or 4 (a floor drawn in a file with a section of area 1, 2027-01-02).
        var known = was.SelectMany(t => t.Value.SelectMany(r => keys.Where(k => r.ContainsKey(k) && (k != "Area" || OfAreas(t.Key))).Select(k => k + "=" + r[k]))).ToHashSet(StringComparer.Ordinal);
        var o = engine.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.OrdinalIgnoreCase);
        // A curved frame made straight has its design procedure and load transfer rows again, as SAP2000's straight frames do (F1b).
        static HashSet<string> Curved(Dictionary<string, List<Dictionary<string, string>>> t) => [.. (t.GetValueOrDefault(CurveTable) ?? []).Select(r => S(r, "Frame"))];
        var straight = Curved(was); straight.ExceptWith(Curved(engine));
        if (straight.Count > 0)
            foreach (var t in new[] { "FRAME DESIGN PROCEDURES", "FRAME LOAD TRANSFER OPTIONS" })
                foreach (var r in (back.GetValueOrDefault(t) ?? []).Where(r => straight.Contains(S(r, "Frame")) && !(o.GetValueOrDefault(t) ?? []).Exists(x => S(x, "Frame") == S(r, "Frame"))))
                    (o.TryGetValue(t, out var rows) ? rows : o[t] = []).Add(r);
        // What an auto wind takes from a new diaphragm is SAP2000's own to work out (SdbEdits.WindsTakeDiaphragms).
        if (NewDiaphragms(was, engine) is { Count: > 0 } made && back.TryGetValue(SdbWind.ExposureTable, out var exposures))
        {
            var kept = o.TryGetValue(SdbWind.ExposureTable, out var given) ? given : [];
            kept.RemoveAll(r => made.Contains(S(r, "Diaphragm")));
            kept.AddRange(exposures.Where(r => made.Contains(S(r, "Diaphragm"))));
            o[SdbWind.ExposureTable] = kept;
        }
        // A section given another shape is SAP2000's new section of that shape in the old one's place (P7 TRANSVERSE BEAMS,
        // 2026-12-14): its derived values and companion rows are SAP2000's, and only what the Engine set stays its own.
        const string generalTable = "FRAME SECTION PROPERTIES 01 - GENERAL";
        var oldShapes = (was.GetValueOrDefault(generalTable) ?? []).ToDictionary(r => S(r, "SectionName"), r => S(r, "Shape"), StringComparer.Ordinal);
        if (o.TryGetValue(generalTable, out var generals))
            for (var i = 0; i < generals.Count; i++)
            {
                var r = generals[i];
                if (!oldShapes.TryGetValue(S(r, "SectionName"), out var had) || had == S(r, "Shape") || S(r, "FromFile") == "Yes") continue;
                var name = S(r, "SectionName");
                known.Remove("SectionName=" + name);
                generals[i] = r.Where(kv => kv.Key is "SectionName" or "Material" or "Shape" or "t3" or "t2" or "tf" or "tw" or "t2b" or "tfb" or "FilletRadius" or "Color" || kv.Key.EndsWith("Mod", StringComparison.Ordinal))
                    .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
                foreach (var (t, rows) in o.Where(kv => kv.Key.StartsWith("FRAME SECTION PROPERTIES", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals(generalTable, StringComparison.OrdinalIgnoreCase)))
                    rows.RemoveAll(x => S(x, "SectionName") == name);
            }
        // A steel shape given fillets, or others, has SAP2000's outline values from then on, as a new one with them has.
        foreach (var r in o.GetValueOrDefault(generalTable) ?? [])
            if (S(r, "Shape") is "I/Wide Flange" or "Channel" or "Tee" or "Angle" or "Box/Tube" && oldShapes.GetValueOrDefault(S(r, "SectionName")) == S(r, "Shape")
                && (was[generalTable].Find(x => S(x, "SectionName") == S(r, "SectionName")) is { } plain) && Value(S(plain, "FilletRadius")) != Value(S(r, "FilletRadius")) && S(r, "FilletRadius").Length > 0)
            { oldShapes.Remove(S(r, "SectionName")); known.Remove("SectionName=" + S(r, "SectionName")); }
        // A cold formed shape of other sizes is made anew in its own place, so what the Engine leaves out is the new one's (one-file test, 2027-01-02).
        foreach (var r in o.GetValueOrDefault(generalTable) ?? [])
            if ((ColdFormedCodes.ContainsKey(S(r, "Shape")) || TypedAgain(was[generalTable].Find(x => S(x, "SectionName") == S(r, "SectionName")) ?? [], r)) && oldShapes.GetValueOrDefault(S(r, "SectionName")) == S(r, "Shape") && was[generalTable].Find(x => S(x, "SectionName") == S(r, "SectionName")) is { } thin
                && (TypedAgain(thin, r) || ColdFormedSizes(S(r, "Shape")).Any(x => Num(thin, x.Key) != Num(r, x.Key))))
            { oldShapes.Remove(S(r, "SectionName")); known.Remove("SectionName=" + S(r, "SectionName")); }
        // A material or an area section given another type is SAP2000's new one of that type in the old one's place: its other rows and
        // fields are the file's, as a new one's are (single changes test, 2026-12-23).
        foreach (var (table, key, kinds) in new[] { ("MATERIAL PROPERTIES 01 - GENERAL", "Material", new[] { "Type" }), ("AREA SECTION PROPERTIES", "Section", ["Type", "AreaType"]) })
            foreach (var r in o.GetValueOrDefault(table) ?? [])
                if ((was.GetValueOrDefault(table) ?? []).Find(x => S(x, key) == S(r, key)) is { } before && kinds.Any(k => S(before, k) != S(r, k)))
                {
                    known.Remove(key + "=" + S(r, key));
                    // The rows only its old type had (a steel's yield data once it is a concrete) are gone.
                    if (key == "Material")
                        foreach (var (t, rows) in o.Where(kv => kv.Key.StartsWith("MATERIAL PROPERTIES 03", StringComparison.OrdinalIgnoreCase)))
                            if (!(back.GetValueOrDefault(t) ?? []).Exists(x => S(x, key) == S(r, key))) rows.RemoveAll(x => S(x, key) == S(r, key));
                }
        // Steel, aluminum or cold formed design changed between ASD and LRFD: the factors of the other provision are the program's.
        foreach (var (table, rows) in o.Where(kv => kv.Key.StartsWith("PREFERENCES - ", StringComparison.OrdinalIgnoreCase)))
            if (rows is [var pref] && (was.GetValueOrDefault(table) ?? []) is [var had] && S(had, "Provision") != S(pref, "Provision") && (back.GetValueOrDefault(table) ?? []) is [var saved])
                foreach (var (k, v) in saved) if (k.StartsWith("Omega", StringComparison.Ordinal) || k.StartsWith("Phi", StringComparison.Ordinal)) pref.TryAdd(k, v);
        // A new steel I's torsion constant is SAP2000's own, worked out from its plates (SdbEdits.SapITorsion, as written):
        // the Engine's model keeps the textbook value (define_frame_shape was, every-option test 2026-12-15).
        if (o.TryGetValue(generalTable, out var newSections))
            for (var i = 0; i < newSections.Count; i++)
            {
                var r = newSections[i];
                if (!oldShapes.ContainsKey(S(r, "SectionName")) && S(r, "FromFile") is not ("Yes" or "YES") && (WorkedOut(r) ?? ColdFormedWorkedOut(r) ?? SteelWorkedOut(r)) is { } worked) { newSections[i] = worked; continue; }
                if (oldShapes.ContainsKey(S(r, "SectionName")) || !S(r, "Shape").Equals("I/Wide Flange", StringComparison.OrdinalIgnoreCase) || S(r, "FromFile") is "Yes" or "YES") continue;
                double V(string k) => S(r, k).Length > 0 ? D(r, k) : 0;
                if (V("t3") <= 0) continue;
                // A fillet I's properties are SAP2000's outline values (SdbSave.FilletI.cs), the row's own are not kept.
                if (V("FilletRadius") > 0)
                {
                    if (ShapedFields(1, r) is not { } ff) continue;
                    var fillet = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
                    foreach (var (k, field) in new[] { ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("AS2", "As2"), ("AS3", "As3"), ("S33Top", "S33Top"), ("S33Bot", "S33Bot"),
                        ("S22Left", "S22Left"), ("S22Right", "S22Right"), ("Z33", "Z33"), ("Z22", "Z22"), ("R33", "R33"), ("R22", "R22"), ("Cw", "Cw") }) fillet[k] = N(ff[field]);
                    (fillet["CGOffset2"], fillet["EccV3"]) = (N(ff.GetValueOrDefault("23")), N(ff.GetValueOrDefault("25")));
                    foreach (var k in new[] { "CGOffset3", "EccV2" }) fillet.TryAdd(k, "0");
                    // An I is the same on both sides, so its I23 is 0; SAP2000's own text of one in a cm or an inch model has a last digit there (2.9E-11, NPQ12 U1).
                    fillet["I23"] = "0";
                    fillet.TryAdd("FromFile", "No");
                    newSections[i] = fillet;
                    continue;
                }
                var (b, tf) = (V("t2"), V("tf"));
                var row = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["TorsConst"] = N(SdbEdits.SapITorsion(V("t3"), b, tf, V("tw"), V("t2b") > 0 ? V("t2b") : b, V("tfb") > 0 ? V("tfb") : tf)) };
                // A doubly symmetric I's I22, Z22, Z33 and S22 are SAP2000's own arithmetic too (last digits, the template
                // staggered_truss's A-TRWEBW10 on the pile, 2026-12-16), and the record carries the warping constant, the
                // offsets and eccentricities (0) and FromFile, which the Engine's row may leave out.
                if (ShapedFields(1, row) is { } sf)
                {
                    if (V("t2b") is var bb && (bb == 0 || bb == b) && V("tfb") is var tfb && (tfb == 0 || tfb == tf))
                        foreach (var k in new[] { "I22", "Z22", "Z33", "S22Left", "S22Right", "R22" }) row[k] = N(sf[k]);
                    else
                    {
                        // Two flange sizes: the row's own Z33 and moduli may be an older Engine's, worked out about the centroid.
                        foreach (var k in new[] { "Z33", "S33Top", "S33Bot" }) row[k] = N(sf[k]);
                        (row["CGOffset2"], row["EccV3"]) = (N(sf["23"]), N(sf["25"]));
                    }
                    row.TryAdd("Cw", N(sf["Cw"]));
                }
                foreach (var k in new[] { "CGOffset2", "CGOffset3", "EccV2", "EccV3" }) row.TryAdd(k, "0");
                row.TryAdd("FromFile", "No");
                newSections[i] = row;
            }
        // A frame or area the Engine deleted keeps no rows of its own (its design procedure, its overwrites).
        foreach (var (table, key) in new[] { ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area") })
        {
            // Every frame or area deleted leaves no connectivity table at all (a new model saved into the program's own
            // generic file, whose objects all go first: Ehab 2026-12-07).
            if (!o.TryGetValue(table, out var objects) && !was.ContainsKey(table)) continue;
            var alive = (objects ?? []).Select(r => S(r, key)).ToHashSet(StringComparer.Ordinal);
            var dead = (was.GetValueOrDefault(table) ?? []).Select(r => S(r, key)).Where(n => !alive.Contains(n)).ToHashSet(StringComparer.Ordinal);
            if (dead.Count > 0) foreach (var rows in o.Values) rows.RemoveAll(r => r.TryGetValue(key, out var v) && dead.Contains(v) && KeyOf(r) == key);
        }
        // A new frame's or area's design overwrites at the program's defaults: SAP2000 keeps no row for them until set.
        foreach (var (table, rows) in o.Where(kv => kv.Key.StartsWith("OVERWRITES -", StringComparison.OrdinalIgnoreCase)))
        {
            var saved = (back.GetValueOrDefault(table) ?? []).Select(r => KeyOf(r) is { } k ? k + "=" + r[k] : "").ToHashSet(StringComparer.Ordinal);
            // An overwrite the user leaves out of the row is the program's own, as SAP2000's row says (0, No or "Program Determined").
            var filed = (back.GetValueOrDefault(table) ?? []).Where(r => r.ContainsKey("Frame")).DistinctBy(r => r["Frame"]).ToDictionary(r => r["Frame"], StringComparer.Ordinal);
            foreach (var r in rows)
                if (r.TryGetValue("Frame", out var fr) && filed.GetValueOrDefault(fr) is { } own)
                    foreach (var (k, v) in own) if (Value(v) is "0" or "NO" || v.StartsWith("Program", StringComparison.OrdinalIgnoreCase)) r.TryAdd(k, v);
            rows.RemoveAll(r => KeyOf(r) is { } k && k is "Frame" or "Area" && !known.Contains(k + "=" + r[k]) && !saved.Contains(k + "=" + r[k])
                && r.Where(kv => kv.Key != k).All(kv => Value(kv.Value) is "0" || kv.Value.StartsWith("Program", StringComparison.OrdinalIgnoreCase)));
        }
        // A system a reference line stands in has a line at 0 without a name on each axis it had none on, as SAP2000 gives it (CK3-ref-none, 2026-12-31).
        foreach (var system in (o.GetValueOrDefault("GENERAL REFERENCE LINE 01 - GENERAL") ?? []).Select(r => S(r, "CoordSys")).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            List<Dictionary<string, string>> Of(Dictionary<string, List<Dictionary<string, string>>> t) => (t.GetValueOrDefault("GRID LINES") ?? []).Where(r => S(r, "CoordSys").Equals(system, StringComparison.OrdinalIgnoreCase)).ToList();
            var (mine, filled) = (Of(o), Of(back));
            var unnamed = filled.Where(r => S(r, "GridID").Length == 0 && Value(S(r, "XRYZCoord") + S(r, "TAngle")) == "0" && !mine.Exists(m => S(m, "AxisDir") == S(r, "AxisDir"))).ToList();
            if (unnamed.Count == 0) continue;
            if (!o.TryGetValue("GRID LINES", out var lines)) o["GRID LINES"] = lines = [];
            lines.AddRange(unnamed.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)));
            // The bubble size and whether all lines are shown stand on the system's first line.
            foreach (var r in mine) foreach (var k in new[] { "BubbleSize", "AllVisible" }) if (S(r, k).Length > 0 && !filled.Exists(f => S(f, k).Length > 0 && S(f, "AxisDir") == S(r, "AxisDir"))) r.Remove(k);
        }
        // A new response spectrum case's entry in the first design limit state (SdbEdits.AddResponseSpectrumCase: 0 and 2,
        // as P16a and P17a CPM-RSM hold it) shows in SAP2000's export as a row of that limit state (P17a: Steel Strength
        // CPM-RSM). The Engine keeps no limit states, so the file's rows of a case it added are its own (define_load_case
        // Response Spectrum on P01, every-option test 2026-12-16).
        const string userData = "AUTO COMBINATION OPTION DATA 02 - USER DATA";
        var wasCaseNames = (was.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? []).Select(r => S(r, "Case")).ToHashSet(StringComparer.Ordinal);
        foreach (var name in (o.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? []).Where(r => S(r, "Type").Equals("LinRespSpec", StringComparison.OrdinalIgnoreCase) && !wasCaseNames.Contains(S(r, "Case"))).Select(r => S(r, "Case")).ToList())
            if (!(o.GetValueOrDefault(userData) ?? []).Any(r => S(r, "LCName") == name) && (back.GetValueOrDefault(userData) ?? []).Where(r => S(r, "LCName") == name).ToList() is { Count: > 0 } entries)
                (o.TryGetValue(userData, out var l) ? l : o[userData] = []).AddRange(entries);
        // A case's design type and action that the program determines are SAP2000's to work out: the file's word stands. Also for a case the
        // file has: one defined again whose pattern got another type was refused for the old word (P01's DEAD, 2026-12-23).
        foreach (var r in o.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? [])
            if ((back.GetValueOrDefault("LOAD CASE DEFINITIONS") ?? []).Find(x => S(x, "Case") == S(r, "Case")) is { } made2)
                foreach (var (option, word) in new[] { ("DesTypeOpt", "DesignType"), ("DesActOpt", "DesignAct") })
                    if (S(r, option).Equals("Prog Det", StringComparison.OrdinalIgnoreCase) && S(made2, option).Equals("Prog Det", StringComparison.OrdinalIgnoreCase) && S(made2, word).Length > 0) r[word] = S(made2, word);
        // A new pattern's auto lateral row (or one given another code) holds only what its form changed; the boxes left alone
        // are SAP2000's defaults, which the file has (NBCC 95 with Other, a wind left at its defaults, form check 2026-12-23).
        const string patternTable = "LOAD PATTERN DEFINITIONS";
        var wasCodes = (was.GetValueOrDefault(patternTable) ?? []).GroupBy(r => S(r, "LoadPat")).ToDictionary(g => g.Key, g => S(g.First(), "AutoLoad"), StringComparer.Ordinal);
        var newCodes = (o.GetValueOrDefault(patternTable) ?? []).Where(r => S(r, "AutoLoad").Length > 0 && S(r, "AutoLoad") != wasCodes.GetValueOrDefault(S(r, "LoadPat"))).Select(r => S(r, "LoadPat")).ToHashSet(StringComparer.Ordinal);
        foreach (var (table, rows) in back.Where(kv => newCodes.Count > 0 && (kv.Key.StartsWith("AUTO SEISMIC - ", StringComparison.OrdinalIgnoreCase) || kv.Key.StartsWith("AUTO WIND ", StringComparison.OrdinalIgnoreCase))))
            foreach (var g in rows.Where(r => newCodes.Contains(S(r, "LoadPat"))).GroupBy(r => S(r, "LoadPat")))
            {
                var mine = (o.GetValueOrDefault(table) ?? []).Where(r => S(r, "LoadPat") == g.Key).ToList();
                // Widths the engineer typed are never taken from the file: they must be the Engine's rows.
                if (mine.Count == 0 && table.Equals(SdbWind.ExposureTable, StringComparison.OrdinalIgnoreCase)
                    && o.Any(kv => kv.Key.StartsWith("AUTO WIND - ", StringComparison.OrdinalIgnoreCase) && kv.Value.Exists(r => S(r, "LoadPat") == g.Key && S(r, "ExpWidth").StartsWith("User", StringComparison.OrdinalIgnoreCase)))) continue;
                if (mine.Count == 0) (o.TryGetValue(table, out var l) ? l : o[table] = []).AddRange(g);
                else if (mine.Count == 1 && g.Count() == 1)
                {
                    var all = new Dictionary<string, string>(mine[0], StringComparer.OrdinalIgnoreCase);
                    foreach (var (k, v) in g.First()) all.TryAdd(k, v);
                    o[table][o[table].IndexOf(mine[0])] = all;
                }
            }
        foreach (var (table, rows) in back)
        {
            foreach (var g in rows.Where(r => KeyOf(r) is { } k && !known.Contains(k + "=" + r[k])).GroupBy(r => KeyOf(r) + "=" + r[KeyOf(r)!]))
            {
                var mine = (o.GetValueOrDefault(table) ?? []).Where(r => KeyOf(r) is { } k && k + "=" + r[k] == g.Key).ToList();
                // A whole new definition's object rows (joints, frames) are not here: only rows keyed by the definition.
                var engineHasDefinition = o.Values.SelectMany(x => x).Any(r => KeyOf(r) is { } k && k + "=" + r[k] == g.Key);
                if (!engineHasDefinition) continue;
                if (mine.Count == 0) { (o.TryGetValue(table, out var l) ? l : o[table] = []).AddRange(g); continue; }
                if (mine.Count != g.Count()) continue;
                var pairs = mine.Zip(g).ToList();
                if (pairs.All(p => p.First.Keys.Intersect(p.Second.Keys, StringComparer.OrdinalIgnoreCase).Where(k => !k.Equals("GUID", StringComparison.OrdinalIgnoreCase) && !k.Equals("Notes", StringComparison.OrdinalIgnoreCase))
                        .Where(k => !(table.StartsWith("MATERIAL PROPERTIES", StringComparison.OrdinalIgnoreCase) && k is "SFc" or "UnitMass"))
                        .All(k => Value(S(p.First, k)) == Value(S(p.Second, k)))))
                {
                    var list = o[table];
                    foreach (var (e, f) in pairs) list[list.IndexOf(e)] = f;
                }
            }
        }
        return o;
    }

    /// <summary>An area's corners from the smallest name on, in the same order: SAP2000 may start a reversed area from
    /// another corner (button test Model-B area 10), and it is the same area.</summary>
    static Dictionary<string, string> Turned(Dictionary<string, string> r)
    {
        var keys = r.Keys.Where(k => k.StartsWith("Joint", StringComparison.OrdinalIgnoreCase) && int.TryParse(k.AsSpan(5), out _)).OrderBy(k => int.Parse(k.AsSpan(5), CultureInfo.InvariantCulture)).ToList();
        if (keys.Count < 3) return r;
        var joints = keys.Select(k => r[k]).ToList();
        var first = joints.IndexOf(joints.Min(StringComparer.Ordinal)!);
        var o = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < keys.Count; i++) o[keys[i]] = joints[(first + i) % joints.Count];
        return o;
    }

    /// <summary>A row that says only what a frame has anyway: offsets of 0 at both ends, or the centroid insertion point
    /// with no joint offsets. SAP2000's own save P07 (pile, end offsets on frame 213) reads with such rows for the frames
    /// after it, so they are not a difference (button test, 2026-12-05).</summary>
    static bool Plain(string table, Dictionary<string, string> r)
    {
        bool Zero(string k) => !r.ContainsKey(k) || Value(S(r, k)) == "0";
        if (table.Equals("FRAME OFFSET ALONG LENGTH ASSIGNMENTS", StringComparison.OrdinalIgnoreCase))
            return !S(r, "Type").Equals("Automatic", StringComparison.OrdinalIgnoreCase) && Zero("LengthI") && Zero("LengthJ") && Zero("RigidFactor");
        if (table.Equals("FRAME INSERTION POINT ASSIGNMENTS", StringComparison.OrdinalIgnoreCase))
            return (S(r, "CardinalPt") is var c && (c.Length == 0 || c.StartsWith("10", StringComparison.Ordinal)))
                && new[] { "JtOffsetXI", "JtOffsetYI", "JtOffsetZI", "JtOffsetXJ", "JtOffsetYJ", "JtOffsetZJ" }.All(Zero) && !Yes(r, "Mirror2") && !Yes(r, "Mirror3") && !S(r, "Transform").Equals("No", StringComparison.OrdinalIgnoreCase);
        // A frame's design overwrites all left to the program (zeros, "Program Determined") say what no row says: a frame
        // the Engine divides or replicates carries its source's such row, a frame SAP2000 adds has none (button test).
        if (table.StartsWith("OVERWRITES - ", StringComparison.OrdinalIgnoreCase))
            return r.Where(kv => !kv.Key.Equals("Frame", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("Area", StringComparison.OrdinalIgnoreCase))
                .All(kv => Value(kv.Value) == "0" || kv.Value is "Program Determined" or "Prog Det" or "No");
        return false;
    }

    /// <summary>A row of the file with a frame's design overwrites nobody set, where SAP2000 shows its own word or number for some items and not
    /// "Program Determined" (a rolled section, C3): the records every frame of a design gets with the first overwrite (2026-12-24).</summary>
    static bool Untouched(string table, Dictionary<string, string> r) =>
        table.StartsWith("OVERWRITES - ", StringComparison.OrdinalIgnoreCase) && SapDesign.Of(table) is var (kind, code)
            && Plain(table, r.Where(kv => !SapDesign.ShowsOwnWord(code, kv.Key) && !SapDesign.ShowsOwnNumber(kind, code, kv.Key) && SapDesign.PlaceOf(kind, 'O', code, kv.Key)?.Type != 'U').ToDictionary(StringComparer.OrdinalIgnoreCase));

    /// <summary>A combination's options (type, design use) as on every one of its rows: SAP2000's export gives them on
    /// some rows only, and a combination the Engine rewrites (one naming a deleted combination) gives them on its first
    /// (button test, Model-B delete_definition, 2026-12-05).</summary>
    // heads: the file's rows, whose header a combination keeps when the Engine's copy lost its first row (an entry naming
    // a deleted combination; SAP2000 moves the header to the next entry, Model-B button test 2026-12-05).
    static List<Dictionary<string, string>> CombosFilled(List<Dictionary<string, string>> rows, List<Dictionary<string, string>>? heads = null)
    {
        var first = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var r in rows) if (S(r, "ComboType") != "") first.TryAdd(S(r, "ComboName"), r);
        foreach (var r in heads ?? []) if (S(r, "ComboType") != "") first.TryAdd(S(r, "ComboName"), r);
        foreach (var r in rows) first.TryAdd(S(r, "ComboName"), r);
        return rows.Select(r =>
        {
            var head = first[S(r, "ComboName")];
            var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in head) if (k is not ("CaseName" or "ScaleFactor" or "CaseType" or "GUID" or "Notes") && !c.ContainsKey(k)) c[k] = v;
            return c;
        }).ToList();
    }

    /// <summary>The value a cable's new shape gives (the field its CableType takes), or null when its shape did not change.</summary>
    static double? CableShapeChanged(Dictionary<string, string>? before, Dictionary<string, string> after)
    {
        var field = CableField(S(after, "CableType"));
        if (field is null || S(after, field).Length == 0) return before is null || S(before, "CableType").Equals(S(after, "CableType"), StringComparison.OrdinalIgnoreCase) ? null : double.NaN;
        if (before is not null && S(before, "CableType").Equals(S(after, "CableType"), StringComparison.OrdinalIgnoreCase) && Math.Abs(D(before, field) - D(after, field)) <= 1e-12 * Math.Max(1, Math.Abs(D(after, field)))
            && S(before, "NumSegs") == S(after, "NumSegs") && Z(before, "AddedWt") == Z(after, "AddedWt") && Z(before, "ProjLoad") == Z(after, "ProjLoad")
            && Yes(before, "UseDefGeom") == Yes(after, "UseDefGeom") && Yes(before, "UseFrames") == Yes(after, "UseFrames")) return null;
        return D(after, field);
    }

    static double Z(Dictionary<string, string> r, string k) => S(r, k).Length == 0 ? 0 : D(r, k);

    /// <summary>The CableShapeData field that holds the value a cable type is given by (SAP2000's Cable Data form).</summary>
    static string? CableField(string type) => type.ToUpperInvariant() switch
    {
        "MINIMUM TENSION AT I-END" or "TENSION AT I-END" => "TensionI",
        "MINIMUM TENSION AT J-END" or "TENSION AT J-END" => "TensionJ",
        "HORIZONTAL TENSION COMPONENT" => "TensionHorz",
        "MAXIMUM VERTICAL SAG" => "SagMax",
        "LOW-POINT VERTICAL SAG" => "SagLow",
        "UNDEFORMED LENGTH" => "UnDefLength",
        "UNDEFORMED RELATIVE LENGTH" => "UnDefRelLen",
        _ => null,
    };

    /// <summary>A joint at X, Y and Z of GLOBAL says its place a second time in some rows only, as in a model with joints by radius and angle (2027-01-02).</summary>
    static Dictionary<string, List<Dictionary<string, string>>> Once(Dictionary<string, List<Dictionary<string, string>>> t)
    {
        if (!t.TryGetValue("JOINT COORDINATES", out var rows) || !rows.Exists(r => r.ContainsKey("GlobalX"))) return t;
        return new(t, StringComparer.OrdinalIgnoreCase)
        {
            ["JOINT COORDINATES"] = [.. rows.Select(r => !r.ContainsKey("GlobalX") || !S2k.SapJointSystem.IsGlobal(r) || S(r, "XorR").Length == 0 ? r
                : r.Where(kv => kv.Key is not ("GlobalX" or "GlobalY" or "GlobalZ")).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase))]
        };
    }

    public static List<string> Differences(Dictionary<string, List<Dictionary<string, string>>> file, Dictionary<string, List<Dictionary<string, string>>> engine, IReadOnlyCollection<string>? addedPatterns = null)
    {
        const string combos = "COMBINATION DEFINITIONS";
        if (file.ContainsKey(combos) || engine.ContainsKey(combos))
        {
            file = new(file, StringComparer.OrdinalIgnoreCase) { [combos] = CombosFilled(file.GetValueOrDefault(combos) ?? []) };
            engine = new(engine, StringComparer.OrdinalIgnoreCase) { [combos] = CombosFilled(engine.GetValueOrDefault(combos) ?? [], file.GetValueOrDefault(combos)) };
        }
        var list = new List<string>();
        foreach (var table in file.Keys.Union(engine.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
        {
            var (gone, added) = table.Equals("CONNECTIVITY - AREA", StringComparison.OrdinalIgnoreCase)
                ? Diff((file.GetValueOrDefault(table) ?? []).Select(Turned).ToList(), (engine.GetValueOrDefault(table) ?? []).Select(Turned).ToList())
                : Diff(file.GetValueOrDefault(table) ?? [], engine.GetValueOrDefault(table) ?? []);
            // The load case of a pattern the Engine added is SAP2000's own (EdbSave does the same for ETABS's LOADCASE line),
            // and so are its entries in the design limit-state lists (AUTO COMBINATION OPTION DATA 02, written as SAP2000's
            // saves D01-D03 show: pile model, 2026-12-06).
            bool Own(Dictionary<string, string> r) => addedPatterns is { Count: > 0 } && (table.StartsWith("LOAD CASE", StringComparison.OrdinalIgnoreCase) || table.StartsWith("CASE -", StringComparison.OrdinalIgnoreCase) || table.StartsWith("AUTO COMBINATION OPTION DATA", StringComparison.OrdinalIgnoreCase))
                && addedPatterns.Any(p => r.Values.Contains(p, StringComparer.Ordinal));
            // ALL holds every object by itself: a file of 20.1 lists some of them in it, which says nothing (2027-01-02).
            if (table.Equals("GROUPS 2 - ASSIGNMENTS", StringComparison.OrdinalIgnoreCase)) { gone = [.. gone.Where(r => S(r, "GroupName") != "ALL")]; added = [.. added.Where(r => S(r, "GroupName") != "ALL")]; }
            foreach (var r in gone) if (!Own(r) && !Plain(table, r) && !Untouched(table, r)) list.Add($"only in the file: {table}: {Row(r)}");
            foreach (var r in added) if (!Own(r) && !Plain(table, r)) list.Add($"only in the Engine: {table}: {Row(r)}");
        }
        return list;
    }

    /// <summary>A row of the Engine's that is a row of the file but for the last digits of its numbers is the file's row: a model shown in other
    /// units and back again has 2.713E-09 for 2.714E-09, and the save was refused for it (CSI's own example files, 2027-01-02).</summary>
    static void NumbersOfFile(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        static double? Number(string v) => v.Length > 0 && (char.IsDigit(v[0]) || v[0] is '-' or '.') && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
        static string Texts(Dictionary<string, string> r) => string.Join("|", r.Where(kv => kv.Key is not ("GUID" or "Notes")).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key.ToUpperInvariant() + (Number(kv.Value) is null ? "=" + kv.Value.ToUpperInvariant() : "#")));
        // A material's mass follows its weight in the Engine, and the file's own is rounded by itself: the same weight is the same mass.
        static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) => a.All(kv => kv.Key is "GUID" or "Notes" || kv.Key == "UnitMass" && Number(kv.Value) is { } m && Number(S(b, "UnitMass")) is { } n && Math.Abs(m - n) <= 0.002 * Math.Abs(n) || Number(kv.Value) is not { } x || Number(S(b, kv.Key)) is { } y && Math.Abs(x - y) <= 1e-7 * Math.Max(Math.Abs(x), Math.Abs(y)));
        foreach (var (table, rows) in now)
        {
            if (!was.TryGetValue(table, out var old)) continue;
            var (gone, added) = Diff(old, rows);
            if (gone.Count == 0 || added.Count == 0) continue;
            var by = gone.ToLookup(Texts, StringComparer.Ordinal);
            var used = new HashSet<Dictionary<string, string>>(ReferenceEqualityComparer.Instance);
            foreach (var r in added)
                if (by[Texts(r)].FirstOrDefault(o => !used.Contains(o) && Same(r, o)) is { } own)
                {
                    used.Add(own);
                    foreach (var k in r.Keys.ToList()) if (Number(r[k]) is not null) r[k] = S(own, k);
                }
        }
    }

    static (List<Dictionary<string, string>> Gone, List<Dictionary<string, string>> Added) Diff(List<Dictionary<string, string>> a, List<Dictionary<string, string>> b)
    {
        var count = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in b) count[Row(r)] = count.GetValueOrDefault(Row(r)) + 1;
        var gone = new List<Dictionary<string, string>>();
        foreach (var r in a)
        {
            var k = Row(r);
            if (count.GetValueOrDefault(k) > 0) count[k]--;
            else gone.Add(r);
        }
        var have = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in a) have[Row(r)] = have.GetValueOrDefault(Row(r)) + 1;
        var added = new List<Dictionary<string, string>>();
        foreach (var r in b)
        {
            var k = Row(r);
            if (have.GetValueOrDefault(k) > 0) have[k]--;
            else added.Add(r);
        }
        return (gone, added);
    }

    static string S(Dictionary<string, string> r, string key) => r.TryGetValue(key, out var v) ? v : "";
    /// <summary>Whether a frame strain load's component is a curvature.</summary>
    static bool Curved(Dictionary<string, string> r) => S(r, "Component").StartsWith("Curvature", StringComparison.OrdinalIgnoreCase);
    static double D(Dictionary<string, string> r, string key) =>
        double.TryParse(S(r, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : throw new InvalidDataException($"{key} is not a number ({S(r, key)}) in {Row(r)}");
    /// <summary>A section whose row was typed again whole under its name, so the values SAP2000 works out are not in it any more: it is
    /// written as a new one in its own place (one-file test, 2027-01-02).</summary>
    static bool TypedAgain(Dictionary<string, string> had, Dictionary<string, string> r) => S(had, "Shape") == S(r, "Shape") && S(had, "FromFile") is not ("Yes" or "YES")
        && (S(had, "Color").Length > 0 && S(had, "AMod").Length > 0 && S(r, "Color").Length == 0 && S(r, "AMod").Length == 0 || S(had, "S33Top").Length > 0 && S(had, "R33").Length > 0 && S(r, "S33Top").Length == 0 && S(r, "R33").Length == 0) && (ShapeCode(S(r, "Shape")) is not null || S(r, "Shape") is "Rectangular" or "Circle" or "Trapezoidal");

    static bool TwoFlanges(Dictionary<string, string> r) => Num(r, "t2b") > 0 && Num(r, "t2b") != Num(r, "t2") || Num(r, "tfb") > 0 && Num(r, "tfb") != Num(r, "tf");

    /// <summary>The sizes of a section whose shape the file has none of, which SAP2000's export of it has no column for: Model-B's
    /// general table has no t2b, and dropping it left a new trapezoid with none (every-command rerun 2026-12-15); an I's
    /// fillet radius and its bottom flange of another size go the same way (Model-B got the bottom flange as the top one), and a
    /// channel's shear centre tick, which wrote the channel ticked (2026-12-23).</summary>
    static bool SectionSize(string table, Dictionary<string, string> r, string key) =>
        table.Equals("FRAME SECTION PROPERTIES 01 - GENERAL", StringComparison.OrdinalIgnoreCase) && S(r, "Shape") switch
        {
            "Trapezoidal" => key.Equals("t2b", StringComparison.OrdinalIgnoreCase),
            "I/Wide Flange" when Num(r, "FilletRadius") > 0 || TwoFlanges(r) => key is "t2" or "tf" or "tw" or "t2b" or "tfb" || key == "FilletRadius" && Num(r, "FilletRadius") > 0,
            // The same for a file's first steel I, tube or pipe (C2g C2-STEEL on Y1p, 2026-12-23).
            "Channel" when key is "t2" or "IncludeSCAn" => true,
            "Angle" when key is "t2" => true,
            "Double Angle" or "Double Channel" when key is "t2" or "dis" => true,
            "I/Wide Flange" or "Channel" or "Tee" or "Angle" or "Double Angle" or "Double Channel" or "Box/Tube" or "Pipe" => key.ToLowerInvariant() is "tf" or "tw" or "t2b" or "tfb" or "filletradius",
            _ => false,
        };
    /// <summary>A table's fields SAP2000 exports only on a row that uses them.</summary>
    // A response spectrum or modal history case names its modal case in "Load Case Definitions" (P17a CPM-RSM
    // ModalCase=CPM-MOD): a file with no such case has no ModalCase column, and dropping it lost the Engine's modal case
    // (define_load_case Response Spectrum on P01 and Model-B, every-option test 2026-12-16).
    // A hyperstatic case names its base case there too (P17a BaseCase=CPM-PT8), and the Engine's scale other than 1 goes
    // in as Scale for the save to refuse by name: dropped, a file with no hyperstatic case lost both (every-option test,
    // define_hyperstatic_case on P01 and Model-B, 2026-12-16).
    // A lane's discretization factors and a vehicle load's axle and distances are on the rows that use them (S02, P2, 2026-12-22).
    // A section cut's design type and angle are on design cuts only: a file with analysis cuts alone lost a new design cut's (2026-12-22).
    // A grid line's label (GridID) is exported only when the line has one (SdbModel; SAP2000 26 sample): Model-B's lines have
    // none, so dropping it wrote the Engine's new levels CPM-UP1 and CPM-UP2 as unlabelled Z lines, read back as Story3 and
    // Story4 (divide_frames levels on Model-B, cloud .SDB option run 2026-12-17).
    static readonly Dictionary<string, string[]> OnlyWhenUsed = new(StringComparer.OrdinalIgnoreCase) { ["FRAME LOADS - DISTRIBUTED"] = ["FOverLA", "FOverLB", "MOverLA", "MOverLB"], ["FRAME LOADS - POINT"] = ["Force", "Moment"], ["FRAME LOADS - STRAIN"] = ["Strain", "Curvature"], ["CONSTRAINT DEFINITIONS - DIAPHRAGM"] = ["SemiRigid"], ["FRAME LOADS - DEFORMATION"] = SdbEdits.DeformationNames, ["FRAME LOADS - TARGET FORCE"] = [.. SdbEdits.TargetForceNames, .. SdbEdits.TargetForceNames.Select(k => "RelLoc" + k)], ["LINK PROPERTY DEFINITIONS 07 - RUBBER ISOLATOR"] = ["TransK", "TransYield", "Ratio"], ["LINK PROPERTY DEFINITIONS 04 - DAMPER"] = ["TransK", "TransC", "CExp"], ["LINK LOADS - DEFORMATION"] = SdbEdits.DeformationNames, ["LINK LOADS - TARGET FORCE"] = [.. SdbEdits.TargetForceNames, .. SdbEdits.TargetForceNames.Select(k => "RelLoc" + k)], ["MASS SOURCE"] = ["LoadPat", "Multiplier"], ["FRAME SECTION PROPERTIES 01 - GENERAL"] = ["StartSection", DrawnColumn], ["FRAME SECTION PROPERTIES 07 - BUILT UP I"] = ["FyTF", "FyW", "FyBF"], ["FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN"] = ["NumBarsCirc", "NumBars3Dir", "NumBars2Dir", "NumCBars2", "NumCBars3"], ["LOAD CASE DEFINITIONS"] = ["ModalCase", "BaseCase", "Scale"], ["BRIDGE RESPONSE"] = ["Correspond", .. SdbEdits.MovingResultCorrespondence.Select(p => p.Field)], ["LANE DEFINITION DATA"] = ["DiscSpanFac", "DiscLaneFac"], ["SECTION CUTS 1 - GENERAL"] = ["DesignType", "DesignAngle", "ElemSide", "AdvanceAxes", "GlobalX", "GlobalY", "GlobalZ", "AngleA", "AngleB", "AngleC"], ["VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL"] = ["Notes"], ["VEHICLES 1 - STANDARD VEHICLES"] = ["ScaleFactor"], ["FLOOR VIBRATION EXCITATION SETS"] = ["Function"], ["VEHICLES 3 - GENERAL VEHICLES 2 - LOADS"] = ["InterAxle", "InterMinD", "InterMaxD"], ["GRID LINES"] = ["GridID", "TAngle", "AllVisible", "BubbleSize"],
        // A plane or asolid section's own fields, and the temperature of a temperature dependent material's rows (DB, 2026-12-23).
        ["ANALYSIS OPTIONS"] = ["NumParallel", "HingeLnkOpt", "LinkF0"], // in the row only where they are in use (2026-12-31)
        ["PROJECT INFORMATION"] = ["Data"], // no item of the file has a text yet (AR1, PI1)
        ["JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL"] = ["AdvanceAxes"],
        ["FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE"] = ["IsHgeLenRel", "HgeLenRel", "HgeLenAbs", "IntgrType", "SpaceType", "MaxSpace", "NumHgeSpace", "HngAtEnds"], // P19e beside P20e
        ["FRAME HINGE ASSIGNS 09 - HINGE OVERWRITES"] = ["RelLength", "UseHngLenOW", "LimNegStiff"], // HO1, HO3 (2026-12-23)
        [SdbEdits.PanelZoneTable] = ["DoublerPl", "MajorStiff", "MinorStiff", "PZLink", "PZAxesAngle"],
        [SdbEdits.MassTable] = ["AutoBridge", "BridgeObj"], [SdbEdits.MassByWeightTable] = ["AutoBridge", "BridgeObj"],
        // An area's mesh and overwrites have only the columns their own kind uses (Q1m2, Q1j, Q1k, 2026-12-23).
        [SdbEdits.AreaMeshTable] = ["Number1", "Number2", "Max1", "Max2", "PtsFromLine", "PtsFromPt", "RotAngle", "GenMaxSize", "SubMeshSize"],
        ["AREA SECTION PROPERTY DESIGN PARAMETERS"] = ["CoverTop1", "CoverTop2", "CoverBot1", "CoverBot2"], ["AREA SECTION PROPERTY - TIME DEPENDENT"] = ["UserValSize"],
        [SdbEdits.AreaThickTable] = ["ThickPat", "ThickPatSF", "Thick1", "Thick2", "Thick3", "Thick4"], [SdbEdits.AreaOffsetTable] = ["OffsetPat", "OffsetPatSF", "Offset1", "Offset2", "Offset3", "Offset4"],
        ["AREA SECTION PROPERTIES"] = ["Arc", "InComp", "CoordSys", "Type", "DrillDOF", "BendThick", "Thickness"],
        ["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"] = ["Temp"], ["MATERIAL PROPERTIES 03A - STEEL DATA"] = ["Temp"], ["MATERIAL PROPERTIES 03B - CONCRETE DATA"] = ["Temp"],
        ["MATERIAL PROPERTIES 03C - ALUMINUM DATA"] = ["Temp"], ["MATERIAL PROPERTIES 03D - COLD FORMED DATA"] = ["Temp"],
        ["MATERIAL PROPERTIES 03E - REBAR DATA"] = ["Temp"], ["MATERIAL PROPERTIES 03F - TENDON DATA"] = ["Temp"], ["MATERIAL PROPERTIES 06 - DAMPING PARAMETERS"] = ["Temp"], ["MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA"] = ["Temp"] };

    static bool Yes(Dictionary<string, string> r, string key) => S(r, key).Equals("Yes", StringComparison.OrdinalIgnoreCase);
    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>SAP2000's load directions as its tables name them, and the numbers its API (and the file) keep.</summary>
    static readonly Dictionary<string, long> Directions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1"] = 1, ["2"] = 2, ["3"] = 3, ["X"] = 4, ["Y"] = 5, ["Z"] = 6, ["X Projected"] = 7, ["Y Projected"] = 8, ["Z Projected"] = 9, ["X Proj"] = 7, ["Y Proj"] = 8, ["Z Proj"] = 9, ["Gravity"] = 10, ["Gravity Projected"] = 11, ["Grav Proj"] = 11, // "Grav Proj": SAP2000's own word for 11 (sap-cmd2 D11 .$2k, 2026-12-06)
    };

    /// <summary>The tables each step reads; a difference in any other table is refused by name.</summary>
    static readonly HashSet<string> Covered = new(StringComparer.OrdinalIgnoreCase)
    {
        "JOINT COORDINATES", "CONNECTIVITY - FRAME", "FRAME SECTION ASSIGNMENTS", "CONNECTIVITY - AREA", "AREA SECTION ASSIGNMENTS",
        "JOINT RESTRAINT ASSIGNMENTS", "LOAD PATTERN DEFINITIONS", "FRAME LOADS - DISTRIBUTED", "AREA LOADS - UNIFORM", "COMBINATION DEFINITIONS",
        "FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL", "FRAME PROPERTY MODIFIERS", "FRAME RELEASE ASSIGNMENTS 1 - GENERAL",
    };

    /// <summary>What the Engine gives a definition just added that its record does not hold yet, field by field where the reader
    /// takes each from.</summary>
    static void FillNew(SdbEdits e, Dictionary<string, List<Dictionary<string, string>>> now, string name, string key, Func<string, bool> tables, Func<string, bool> fields)
    {
        Dictionary<string, List<Dictionary<string, string>>>? got = null;
        foreach (var (table, rows) in now.Where(kv => tables(kv.Key)))
        {
            if (rows.Where(x => S(x, key) == name).Take(2).ToList() is not [var want] || !want.Any(kv => fields(kv.Key) && kv.Value.Length > 0)) continue;
            got ??= CsiTableText.Parse(SdbModel.S2k(e.Model.Section(1), e.Model.File.Program, e.Model.File.Version).Text);
            if ((got.GetValueOrDefault(table) ?? []).Where(x => S(x, key) == name).Take(2).ToList() is not [var held]) continue;
            bool Alike(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase)
                || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(Math.Abs(x), Math.Abs(y));
            var to = want.Where(kv => fields(kv.Key) && kv.Value.Length > 0 && held.TryGetValue(kv.Key, out var v) && !Alike(v, kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            if (to.Count > 0) e.ChangeRow(table, held, to, ownOnly: true);
        }
    }

    /// <summary>Each difference between the two sets of tables as the writer's edit, or a refusal naming it. Order: new
    /// joints, then what refers to them, then deletions last-first.</summary>
    static List<(string What, Action<SdbEdits> Step)> Plan(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        List<string> refused, List<string> edits, out List<string> addedPatterns)
    {
        // Cables and tendons are frames in the file, so their loads, temperatures and limits are written by the frames' steps.
        (was, now) = (AsFrames(was), AsFrames(now));
        var plan = new List<(string, Action<SdbEdits>)>();
        var deletes = new List<(string, Action<SdbEdits>)>();
        // Definitions go in before the objects that use them, materials before the sections made of them: one save may
        // add a section and the frames drawn with it (every-command test on the .SDB, 2026-12-06).
        var materials = new List<(string, Action<SdbEdits>)>();
        var sections = new List<(string, Action<SdbEdits>)>();
        void Do(string what, Action<SdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        void DoMaterial(string what, Action<SdbEdits> step) { materials.Add((what, step)); edits.Add(what); }
        void DoSection(string what, Action<SdbEdits> step, string? unproven = null) { sections.Add((what, unproven is null ? step : e => { step(e); e.SectionNotProven(unproven); })); edits.Add(what); }
        void Delete(string what, Action<SdbEdits> step) { deletes.Add((what, step)); edits.Add(what); }
        // Coordinate systems go after everything else: what was in one is out of it by then, or deleted.
        var goneSystems = new List<(string, Action<SdbEdits>)>();
        var goneSystemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A row of the file changed in some of its fields: written where the reader takes each from (SdbEdits.ChangeRow), refused with this name
        // when the Engine's row leaves a field out or the file has no place for one.
        void Change(string table, Dictionary<string, string> old, Dictionary<string, string> r, string what)
        {
            var to = old.Keys.Union(r.Keys, StringComparer.OrdinalIgnoreCase).Where(k => k != "GUID" && Value(S(old, k)) != Value(S(r, k))).ToDictionary(k => k, k => S(r, k), StringComparer.OrdinalIgnoreCase);
            // A cover SAP2000 no longer lists goes with its layer of bars, and stays unused in the record; the option goes in before the covers.
            if (table.Equals("AREA SECTION PROPERTY DESIGN PARAMETERS", StringComparison.OrdinalIgnoreCase))
                to = to.Where(k => k.Value.Length > 0 || !k.Key.StartsWith("Cover", StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Key.StartsWith("Cover", StringComparison.OrdinalIgnoreCase)).ToDictionary(k => k.Key, k => k.Value, StringComparer.OrdinalIgnoreCase);
            // Another choice typed: its word first, as its number has a place only then, and the number of the choice it had stays unused in the record
            // (the output stations form gave a spacing where a number was, and the save refused it, 2026-12-31).
            if (KeptNumbers.TryGetValue(table, out var numbers) && to.Keys.Any(k => !numbers.Contains(k, StringComparer.OrdinalIgnoreCase)))
                to = to.Where(k => k.Value.Length > 0 || !numbers.Contains(k.Key, StringComparer.OrdinalIgnoreCase)).OrderBy(k => numbers.Contains(k.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(k => k.Key, k => k.Value, StringComparer.OrdinalIgnoreCase);
            // A note typed with another change goes in by its own step (NotesTyped), as the file may have no place for one in this row.
            if (WithNotes.Any(x => x.Table.Equals(table, StringComparison.OrdinalIgnoreCase))) to.Remove("Notes");
            if (to.Count == 0) return;
            if (to.Values.Any(v => v.Length == 0)) { No($"{what} ({string.Join(", ", to.Select(k => $"{k.Key} {S(old, k.Key)} -> {(k.Value.Length == 0 ? "left out" : k.Value)}"))})"); return; }
            plan.Add(($"{what}: {string.Join(", ", to.Select(k => $"{k.Key} {S(old, k.Key)} -> {k.Value}"))}", e => e.ChangeRow(table, old, to)));
            edits.Add(plan[^1].Item1);
        }
        // What SAP2000 refuses itself is no gap of the Engine's.
        void No(string what) => refused.Add(what.Contains("SAP2000 26.3 itself", StringComparison.Ordinal) ? what : what + " is not written into the .SDB by the Engine yet");
        List<Dictionary<string, string>> T(Dictionary<string, List<Dictionary<string, string>>> t, string name) => t.GetValueOrDefault(name) ?? [];
        Dictionary<string, Dictionary<string, string>> ByKey(Dictionary<string, List<Dictionary<string, string>>> t, string name, string key)
        {
            var d = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (var r in T(t, name)) d.TryAdd(S(r, key), r);
            return d;
        }
        var handled = new HashSet<string>(StringComparer.Ordinal);
        // Objects the plan adds or deletes: their rows in the other tables (output stations, design procedures, the load
        // case of a new pattern...) are the writer's own consequences, checked by the read-back, not refused here.
        var owned = new HashSet<(string Key, string Name)>();
        void Handled(string table, Dictionary<string, string> row)
        {
            handled.Add(table + "|" + Row(row));
            if (table.Equals("CONNECTIVITY - AREA", StringComparison.OrdinalIgnoreCase)) handled.Add(table + "|" + Row(Turned(row)));
        }

        // A function or load case the Engine renamed: SAP2000's ChangeName changes only its name, as everything else
        // names it by place (P16b: Func.ChangeName CPM-RSW1 to CPM-RSW2, used by RS case CPM-RSX; LoadCases.ChangeName
        // CPM-RSY to CPM-RSZ). The file's tables are read with the new name from here on, so only the rename is planned.
        // Before everything else: the later steps know each by its new name.
        var renames = new List<(string, Action<SdbEdits>)>();
        void Rename(string what, Action<SdbEdits> step) { renames.Add((what, step)); edits.Add(what); }
        foreach (var (kind, old, name) in Renames(was, now))
        {
            was = WithName(was, kind, old, name);
            if (kind == "function") Rename($"rename function {old} to {name}", e => e.RenameFunction(old, name));
            else if (kind == "pattern") Rename($"rename load pattern {old} to {name}", e => e.RenameLoadPattern(old, name));
            else if (kind == "material") Rename($"rename material {old} to {name}", e => e.RenameMaterial(old, name));
            else Rename($"rename load case {old} to {name}", e => e.RenameLoadCase(old, name));
        }

        foreach (var (kind, table, key, list) in NamedInPlace)
        {
            var names = RenamedInPlace(was, now, table, key);
            // A section whose other settings the Engine left behind with the old name is made anew, with the program's own.
            if (kind.EndsWith("section", StringComparison.Ordinal))
                foreach (var (old, name) in names.ToList())
                    if (was.Any(t => t.Key.Contains(" SECTION PROPERT", StringComparison.OrdinalIgnoreCase) && t.Value.Exists(r => S(r, key) == old) && now.GetValueOrDefault(t.Key)?.Exists(r => S(r, key) == name) != true)) names.Remove(old);
            if (names.Count == 0) continue;
            was = WithNames(was, kind, names);
            if (names.Count > 20 || names.Values.Any(names.ContainsKey)) Rename($"give {names.Count} {kind}s new names", e => e.RenameAllInPlace(kind, list, names));
            else foreach (var (old, name) in names) Rename($"rename {kind} {old} to {name}", e => e.RenameInPlace(kind, list, old, name));
        }

        // Load patterns: new ones, like a pattern of the same design type the file has.
        var wasPatterns = ByKey(was, "LOAD PATTERN DEFINITIONS", "LoadPat");
        var nowPatterns = ByKey(now, "LOAD PATTERN DEFINITIONS", "LoadPat");
        addedPatterns = [];
        foreach (var (name, r) in nowPatterns)
        {
            if (wasPatterns.TryGetValue(name, out var old))
            {
                // The auto seismic code is its own step below (S03 to S05); every other field of the row is the pattern's.
                static string But(Dictionary<string, string> x) => Row(x.Where(p => p.Key != "AutoLoad").ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase));
                if (But(old) != But(r) || S(r, "DesignType") != "Quake" && S(old, "AutoLoad") != S(r, "AutoLoad"))
                    if (S(old, "AutoLoad") != S(r, "AutoLoad") && S(r, "DesignType") != "Quake") No($"a change to load pattern {name}");
                    else Change("LOAD PATTERN DEFINITIONS", old.Where(p => p.Key != "AutoLoad").ToDictionary(p => p.Key, p => p.Value), r.Where(p => p.Key != "AutoLoad").ToDictionary(p => p.Key, p => p.Value), $"load pattern {name}");
                Handled("LOAD PATTERN DEFINITIONS", r); Handled("LOAD PATTERN DEFINITIONS", old);
                continue;
            }
            Handled("LOAD PATTERN DEFINITIONS", r);
            var type = S(r, "DesignType");
            var self = S(r, "SelfWtMult");
            // A Prestress pattern alone is written as SAP2000's table import adds one: the pattern, no case (P15f,
            // SdbEdits.AddPrestressPattern). With the Engine's case of its own name it is written as SAP2000's
            // LoadPatterns.Add with its case adds one (P16a, 2026-12-16): like a Live or Other pattern, design type 34,
            // its linear static case codes 34 and 5 (SdbEdits.AddLoadPattern).
            var prestress = type.Equals("Prestress", StringComparison.OrdinalIgnoreCase) && !r.ContainsKey("AutoLoad");
            if (prestress && !ByKey(now, "LOAD CASE DEFINITIONS", "Case").ContainsKey(name))
            {
                owned.Add(("LoadPat", name));
                Do($"add load pattern {name} ({type})", e => e.AddPrestressPattern(name, D(r, "SelfWtMult")));
                continue;
            }
            var like = prestress
                ? wasPatterns.Values.FirstOrDefault(p => S(p, "SelfWtMult") == self && !p.ContainsKey("AutoLoad") && S(p, "DesignType") is "Live" or "Other")
                    ?? wasPatterns.Values.FirstOrDefault(p => !p.ContainsKey("AutoLoad") && S(p, "DesignType") is "Live" or "Other")
                : wasPatterns.Values.FirstOrDefault(p => S(p, "DesignType").Equals(type, StringComparison.OrdinalIgnoreCase) && S(p, "SelfWtMult") == self && !p.ContainsKey("AutoLoad"))
                ?? wasPatterns.Values.FirstOrDefault(p => S(p, "DesignType").Equals(type, StringComparison.OrdinalIgnoreCase) && !p.ContainsKey("AutoLoad"))
                ?? wasPatterns.Values.FirstOrDefault(p => S(p, "SelfWtMult") == self && !p.ContainsKey("AutoLoad") && S(p, "DesignType") is "Live" or "Other")
                // SAP2000's own new model has DEAD alone: its LIVE differs from that DEAD in the type, the self weight and the places only
                // (00-base of 2026-12-04, both patterns and both cases; 2027-01-01).
                ?? wasPatterns.Values.FirstOrDefault(p => !p.ContainsKey("AutoLoad") && S(p, "DesignType") == "Dead");
            // A Quake or Wind pattern with no auto lateral load (AutoLoad=None in SAP2000's own export) is written like a
            // Live or Other one with its own type (sap-cmd C02 to C05, Ahmed 2026-12-06); an auto lateral load is not.
            var noAuto = !r.ContainsKey("AutoLoad") || type is "Quake" or "Wind" && S(r, "AutoLoad") == "None";
            // A Quake or Wind pattern with an auto lateral code: the pattern as above, then its code's row (SeismicRows and WindRows, below).
            if (type == "Quake" && (SdbSeismic.Find(S(r, "AutoLoad")) is not null || S(r, "AutoLoad").Equals(SdbSeismic.UserWord, StringComparison.OrdinalIgnoreCase)) || type == "Wind" && SdbWind.Find(S(r, "AutoLoad")) is not null) noAuto = true;
            if (like is null || !noAuto) { No($"load pattern {name} ({type})"); continue; }
            long? designType = S(like, "DesignType").Equals(type, StringComparison.OrdinalIgnoreCase) ? null : type switch { "Super Dead" => 2, "Live" => 3, "Quake" => 5, "Wind" => 6, "Other" => 8, "Prestress" => 34, "Reducible Live" or "Reduce Live" => 4, "Snow" => 7, "Temperature" => 10, "Roof Live" => 11, "Notional" => 12, _ => -1 };
            if (designType == -1) { No($"load pattern {name} ({type})"); continue; }
            var from = S(like, "LoadPat");
            addedPatterns.Add(name);
            owned.Add(("Case", name)); owned.Add(("LoadPat", name));
            Do($"add load pattern {name} ({type})", e => e.AddLoadPattern(name, from, designType));
            // Its own self weight multiplier, as SAP2000's table edit sets it (SdbEdits.ProvenFields, x022).
            if (S(like, "SelfWtMult") != self) Do($"load pattern {name}: self weight multiplier {self}", e => e.SetField("LOAD PATTERN DEFINITIONS", e.FindRow("LOAD PATTERN DEFINITIONS", "LoadPat", name), "SelfWtMult", self));
        }
        // A deleted pattern goes after its case and its loads (below, SdbEdits.DeleteLoadPattern; sap-cmd4 F01, F02), with
        // its auto lateral load (X8h, 2026-12-22).
        var deletedPatterns = new List<string>();
        foreach (var name in wasPatterns.Keys.Where(n => !nowPatterns.ContainsKey(n)))
        {
            Handled("LOAD PATTERN DEFINITIONS", wasPatterns[name]);
            owned.Add(("LoadPat", name));
            deletedPatterns.Add(name);
        }

        // A new coordinate system with its own grid lines (Define > Coordinate Systems/Grids > Add New System; S09b CSYS1 and CSYS2),
        // before the loads and axes that are given in one (C2a CSYS-T).
        var newSystems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        {
            var had = ByKey(was, "COORDINATE SYSTEMS", "Name");
            // A general grid's lines: straight ones and arcs, in the program's colours or the user's (F5 GEN1, F8 GEN2, 2026-12-22); null when refused.
            string[] given = ["Blue", "Green", "Cyan"]; // the colours SAP2000 gave F5's three lines, in turn
            List<SdbEdits.GeneralLine>? General(string name)
            {
                var own = T(now, "GENERAL GRIDS").Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var g in own) Handled("GENERAL GRIDS", g);
                static bool Arc(Dictionary<string, string> g) => S(g, "LineType").Equals("Arc", StringComparison.OrdinalIgnoreCase);
                if (own.Find(g => !(Arc(g) ? S(g, "XC").Length > 0 && S(g, "YC").Length > 0 : S(g, "LineType") is "" or "Straight" or "STRAIGHT")) is { } other) { No($"general grid {name}'s line {S(other, "GridID")} ({Row(other)}): it is neither straight nor an arc with a centre"); return null; }
                return own.Select((g, n) => new SdbEdits.GeneralLine(S(g, "GridID"), D(g, "X1"), D(g, "Y1"), D(g, "X2"), D(g, "Y2"), !S(g, "PrimaryGrid").Equals("No", StringComparison.OrdinalIgnoreCase),
                    Color(S(g, "LineColor") is { Length: > 0 } lc ? lc : given[n % 3]), D(g, "BubbleSize"), Yes(g, "SwitchBub"), !S(g, "Visible").Equals("No", StringComparison.OrdinalIgnoreCase), Arc(g) ? (D(g, "XC"), D(g, "YC")) : null, Yes(g, "ColorByUser"))).ToList();
            }
            // One the Engine deleted, with its grid lines (Define > Coordinate Systems/Grids > Delete System).
            foreach (var (name, r) in had.Where(kv => kv.Key != "GLOBAL" && !ByKey(now, "COORDINATE SYSTEMS", "Name").ContainsKey(kv.Key)))
            {
                Handled("COORDINATE SYSTEMS", r);
                foreach (var t in new[] { "GRID LINES", "GENERAL GRIDS" }) foreach (var g in T(was, t).Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase))) Handled(t, g);
                goneSystemNames.Add(name);
                goneSystems.Add(($"delete coordinate system {name}", e => e.DeleteCoordinateSystem(name)));
                edits.Add($"delete coordinate system {name}");
            }
            static bool IsGeneral(Dictionary<string, string> r) => S(r, "Type").Equals("General", StringComparison.OrdinalIgnoreCase);
            static double Origin(Dictionary<string, string> x, string k) => S(x, k).Length == 0 ? 0 : D(x, k);
            // A system of the file (not GLOBAL) turned Cartesian or cylindrical, or given its first line along an axis or left without one, is made
            // anew in its own place, as a new one is: there is no line to copy (one-file test, 2027-01-02: CPM-CS of one X line given Y and Z ones).
            bool Anew(string name, Dictionary<string, string> r)
            {
                if (name.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) || IsGeneral(r) || !had.TryGetValue(name, out var old)) return false;
                string Axes(Dictionary<string, List<Dictionary<string, string>>> t) => string.Concat(T(t, "GRID LINES").Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase)).Select(g => S(g, "AxisDir").ToUpperInvariant()).Distinct().Order(StringComparer.Ordinal));
                return S(old, "Type") != S(r, "Type") || Axes(was) != Axes(now);
            }
            // A Cartesian or cylindrical system the file has, moved or turned (DD7: cylindrical CSYS2 to 2, 3, 0 and 30 degrees about Z).
            foreach (var (name, r) in ByKey(now, "COORDINATE SYSTEMS", "Name").Where(kv => !IsGeneral(kv.Value) && had.TryGetValue(kv.Key, out var old) && S(old, "Type") == S(kv.Value, "Type") && Row(old) != Row(kv.Value) && !Anew(kv.Key, kv.Value)))
            {
                Handled("COORDINATE SYSTEMS", had[name]); Handled("COORDINATE SYSTEMS", r);
                Do($"move or turn system {name}", e => e.PlaceCoordinateSystem(name, Origin(r, "X"), Origin(r, "Y"), Origin(r, "Z"), Origin(r, "AboutZ"), Origin(r, "AboutY"), Origin(r, "AboutX")));
            }
            foreach (var (name, r) in ByKey(now, "COORDINATE SYSTEMS", "Name").Where(kv => IsGeneral(kv.Value) && had.ContainsKey(kv.Key)))
            {
                newSystems.Add(name);
                string Lines(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", T(t, "GENERAL GRIDS").Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase)).Select(Row));
                static string Place(Dictionary<string, string> x) => Row(x.Where(kv => kv.Key != "Type").ToDictionary(kv => kv.Key, kv => kv.Value));
                var before = had[name];
                if (Place(before) != Place(r)) Do($"move or turn general system {name}", e => e.PlaceCoordinateSystem(name, Origin(r, "X"), Origin(r, "Y"), Origin(r, "Z"), Origin(r, "AboutZ"), Origin(r, "AboutY"), Origin(r, "AboutX")));
                Handled("COORDINATE SYSTEMS", before); Handled("COORDINATE SYSTEMS", r);
                foreach (var t in new[] { was, now }) foreach (var g in T(t, "GRID LINES").Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase))) Handled("GRID LINES", g);
                foreach (var g in T(was, "GENERAL GRIDS").Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase))) Handled("GENERAL GRIDS", g);
                var same = IsGeneral(before) && Lines(was) == Lines(now);
                if (General(name) is { } drawn && !same) Do($"{(IsGeneral(before) ? "general grid" : "convert to general grid")} {name} with {drawn.Count} lines", e => e.SetGeneralSystem(name, drawn));
            }
            foreach (var (name, r) in ByKey(now, "COORDINATE SYSTEMS", "Name").Where(kv => !had.ContainsKey(kv.Key) || Anew(kv.Key, kv.Value)))
            {
                newSystems.Add(name);
                var again = had.TryGetValue(name, out var before);
                if (again)
                {
                    Handled("COORDINATE SYSTEMS", before!);
                    foreach (var t in new[] { "GRID LINES", "GENERAL GRIDS" }) foreach (var g in T(was, t).Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase))) Handled(t, g);
                }
                Handled("COORDINATE SYSTEMS", r);
                var rows = T(now, "GRID LINES").Where(g => S(g, "CoordSys").Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var g in rows) Handled("GRID LINES", g);
                if (IsGeneral(r))
                {
                    if (rows.Count > 0) { No($"general grid {name} with Z grid lines: SAP2000 26.3 refuses Grid Lines rows on a general system (F8, 2026-12-22)"); continue; }
                    double At0(string k) => S(r, k).Length == 0 ? 0 : D(r, k);
                    var fresh = General(name);
                    if (fresh is not null) Do($"add general grid {name} with {fresh.Count} lines", e => e.AddGeneralSystem(name, At0("X"), At0("Y"), At0("Z"), At0("AboutZ"), At0("AboutY"), At0("AboutX"), fresh));
                    continue;
                }
                var cylindrical = S(r, "Type").Equals("Cylindrical", StringComparison.OrdinalIgnoreCase);
                if (rows.Find(g => S(g, "AxisDir") == "T" && S(g, "TAngle").Length == 0 || S(g, "AxisDir") is not ("X" or "Y" or "Z" or "R" or "T")) is { } odd) { No($"grid line {Row(odd)}"); continue; }
                double Of(string k) => S(r, k).Length == 0 ? 0 : D(r, k);
                var lines = rows.Select(g => new SdbEdits.SystemLine(S(g, "AxisDir") switch { "X" or "R" => 0, "Y" or "T" => 1, _ => 2 }, S(g, "GridID"), D(g, S(g, "AxisDir") == "T" ? "TAngle" : "XRYZCoord"),
                    S(g, "LineType") is "" or "Primary", Color(S(g, "LineColor") is { Length: > 0 } c ? c : "Gray8Dark"), S(g, "Visible") != "No", S(g, "BubbleLoc") == "Start")).ToList();
                double? bubble = rows.Select(g => S(g, "BubbleSize")).FirstOrDefault(v => v.Length > 0) is { } b ? double.Parse(b, CultureInfo.InvariantCulture) : null;
                var shown = !rows.Exists(g => S(g, "AllVisible") == "No");
                Do($"{(again ? "make anew the" : "add")} {(cylindrical ? "cylindrical" : "Cartesian")} system {name} with {lines.Count} grid lines", e => e.SetCoordinateSystem(name, Of("X"), Of("Y"), Of("Z"), Of("AboutZ"), Of("AboutY"), Of("AboutX"), cylindrical, lines, bubble, shown));
            }
        }

        // Joints: new ones, moved ones, deleted ones (by name).
        var wasJoints = ByKey(was, "JOINT COORDINATES", "Joint");
        // Joints a new frame or area uses are made with it, as SAP2000 makes them (PR 531 AddJoint forObject).
        var usedByNew = new HashSet<string>(StringComparer.Ordinal);
        // The same for one the file has, put on them (C2d, 2026-12-23: SAP2000's Move gave F-AX, F-AY and A-AX new joints).
        foreach (var table in new[] { "CONNECTIVITY - FRAME", "CONNECTIVITY - AREA", "CONNECTIVITY - SOLID", "CONNECTIVITY - CABLE" })
            foreach (var r in T(now, table)) foreach (var (k, v) in r) if (k.StartsWith("Joint", StringComparison.OrdinalIgnoreCase) && !wasJoints.ContainsKey(v)) usedByNew.Add(v);
        var nowJoints = ByKey(now, "JOINT COORDINATES", "Joint");
        static (double, double, double) Xyz(Dictionary<string, string> r) => r.ContainsKey("GlobalX") ? (D(r, "GlobalX"), D(r, "GlobalY"), D(r, "GlobalZ")) : (D(r, "XorR"), D(r, "Y"), D(r, "Z"));
        static Dictionary<string, string> Beside(Dictionary<string, string> r) => r.Where(kv => !kv.Key.StartsWith("Global", StringComparison.OrdinalIgnoreCase)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        // The joints that move, in one go: an area is looked at when the last of them has moved (a story moved, 2026-12-24).
        var lastMoved = nowJoints.LastOrDefault(j => wasJoints.TryGetValue(j.Key, out var o) && Xyz(o) != Xyz(j.Value)).Key;
        foreach (var (name, r) in nowJoints)
        {
            Handled("JOINT COORDINATES", r);
            if (!S(r, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) && r.ContainsKey("CoordSys") || S(r, "CoordType") is { Length: > 0 } ct && ct != "Cartesian") { if (!wasJoints.TryGetValue(name, out var o) || Row(o) != Row(r)) No($"joint {name} in another coordinate system"); continue; }
            var (x, y, z) = Xyz(r);
            if (!wasJoints.TryGetValue(name, out var old)) { owned.Add(("Joint", name)); var forObject = usedByNew.Contains(name); Do($"add joint {name} at ({N(x)}, {N(y)}, {N(z)})", e => e.AddJoint(x, y, z, name, forObject)); continue; }
            Handled("JOINT COORDINATES", old);
            var (x0, y0, z0) = Xyz(old);
            if (x != x0 || y != y0 || z != z0) Do($"move joint {name} by ({N(x - x0)}, {N(y - y0)}, {N(z - z0)})", e => e.MoveJoint(name, x - x0, y - y0, z - z0, name != lastMoved));
            // Its place in GLOBAL said beside its numbers or not is no change: one whose system was deleted says it once only (C2b).
            else if (Beside(old) is var o0 && Beside(r) is var r0 && Row(o0) != Row(r0)) Change("JOINT COORDINATES", o0, r0, $"joint {name}");
        }

        // Frames and their sections.
        var wasFrames = ByKey(was, "CONNECTIVITY - FRAME", "Frame");
        var nowFrames = ByKey(now, "CONNECTIVITY - FRAME", "Frame");
        var wasSections = ByKey(was, "FRAME SECTION ASSIGNMENTS", "Frame");
        var nowSections = ByKey(now, "FRAME SECTION ASSIGNMENTS", "Frame");
        // The curves go after the frames they are on, so a frame drawn and curved before the save is added first (F1a, 2026-12-22).
        var curveSteps = new List<(string Name, Action<SdbEdits> Edit)>();
        var curvedDone = Curves(was, now, wasFrames, nowFrames, (step, edit) => curveSteps.Add((step, edit)), No, Handled);
        foreach (var (name, r) in nowFrames)
        {
            Handled("CONNECTIVITY - FRAME", r);
            var curveDone = curvedDone.Contains(name);
            var section = nowSections.TryGetValue(name, out var s) ? S(s, "AnalSect") : "";
            if (s is not null) Handled("FRAME SECTION ASSIGNMENTS", s);
            // A frame on an auto select list is given the list; SetFrameSection finds its section (Z6a B1, 2026-12-23).
            var given = s is not null && S(s, "AutoSelect") is { Length: > 0 } listed && listed != "N.A." ? listed : section;
            if (!wasFrames.TryGetValue(name, out var old))
            {
                var (ji, jj) = (S(r, "JointI"), S(r, "JointJ"));
                if (section.Length == 0 || Yes(r, "IsCurved") && !curveDone) { No($"frame {name}"); continue; }
                owned.Add(("Frame", name));
                // A frame without a section (a beam made into a slab) is drawn with any and then given None, as SAP2000 keeps one.
                Do($"add frame {name} from joint {ji} to {jj}, {given}", e => { e.AddFrame(ji, jj, section.Equals("None", StringComparison.OrdinalIgnoreCase) ? e.AnyFrameSection() : section, name); if (section.Equals("None", StringComparison.OrdinalIgnoreCase)) e.SetFrameSection(name, section); else if (given != section) e.SetFrameSection(name, given); });
                continue;
            }
            Handled("CONNECTIVITY - FRAME", old);
            if (!curveDone && Row(old) != Row(r))
            {
                // Reverse (Edit > Reverse Frames): the same frame from its other end, as SAP2000's ChangeConnectivity(J, I)
                // does it in place (SdbEdits.ReverseFrame, Model-B N08): its groups, insertion point and loads stay.
                var swapped = S(old, "JointI") == S(r, "JointJ") && S(old, "JointJ") == S(r, "JointI")
                    && Row(old.Where(kv => kv.Key is not ("JointI" or "JointJ")).ToDictionary()) == Row(r.Where(kv => kv.Key is not ("JointI" or "JointJ")).ToDictionary());
                if (section.Length == 0 || Yes(r, "IsCurved") != Yes(old, "IsCurved") || S(r, "JointI").Length == 0 || S(r, "JointJ").Length == 0) { No($"a change to frame {name}'s joints"); continue; }
                var (ri, rj) = (S(r, "JointI"), S(r, "JointJ"));
                if (!swapped)
                {
                    Do($"put frame {name} on joints {ri} and {rj}", e => e.SetFrameJoints(name, ri, rj));
                    if (wasSections.TryGetValue(name, out var olds3) && s is not null)
                    {
                        Handled("FRAME SECTION ASSIGNMENTS", olds3);
                        if (Row(olds3) != Row(s)) Do($"frame {name}: section {section}", e => e.SetFrameSection(name, section));
                    }
                    continue;
                }
                if (wasSections.TryGetValue(name, out var olds2)) Handled("FRAME SECTION ASSIGNMENTS", olds2);
                Do($"reverse frame {name} (joint {ri} to {rj})", e => e.ReverseFrame(name));
                continue;
            }
            if (wasSections.TryGetValue(name, out var olds)) Handled("FRAME SECTION ASSIGNMENTS", olds);
            if (olds is not null && s is not null && Row(olds) != Row(s))
            {
                // SAP2000's None row has no AutoSelect or MatProp (P1: "Frame=1011   AnalSect=None").
                var none = section.Equals("None", StringComparison.OrdinalIgnoreCase) && !s.ContainsKey("AutoSelect") && !s.ContainsKey("MatProp") && S(olds, "MatProp") is "" or "Default";
                if (!none && (S(olds, "MatProp") != S(s, "MatProp") || section.Length == 0)) Change("FRAME SECTION ASSIGNMENTS", olds, s, $"frame {name}: section assignment");
                else
                {
                    Do($"frame {name}: section {given}", e => e.SetFrameSection(name, given));
                    // None also makes its design procedure No Design, in the same step (NoneFramesNoDesign).
                    if (section.Equals("None", StringComparison.OrdinalIgnoreCase))
                        foreach (var t in new[] { was, now }) foreach (var d in T(t, "FRAME DESIGN PROCEDURES").Where(x => S(x, "Frame") == name)) Handled("FRAME DESIGN PROCEDURES", d);
                }
            }
        }
        foreach (var (step, edit) in curveSteps) Do(step, edit);
        // A new frame whose output stations the model gives (Extrude along a path: 9, as SAP2000's own extrusion).
        foreach (var r in T(now, "FRAME OUTPUT STATION ASSIGNMENTS").Where(r => nowFrames.ContainsKey(S(r, "Frame")) && !wasFrames.ContainsKey(S(r, "Frame"))))
            Do($"frame {S(r, "Frame")}: output stations", e => e.SetOutputStations(S(r, "Frame"), S(r, "StationType").Equals("MaxStaSpcg", StringComparison.OrdinalIgnoreCase) ? D(r, "MaxStaSpcg") : null, S(r, "MinNumSta").Length > 0 ? (long)D(r, "MinNumSta") : 0, S(r, "AddAtElmInt") != "No", S(r, "AddAtPtLoad") != "No"));
        var drawnAt = plan.Count; // new cables and tendons go in here, before the loads on them
        void Draw(string what, Action<SdbEdits> step) { plan.Insert(drawnAt++, (what, step)); edits.Add(what); }
        foreach (var name in wasFrames.Keys.Where(n => !nowFrames.ContainsKey(n)).OrderByDescending(n => n, Numeric))
        {
            Handled("CONNECTIVITY - FRAME", wasFrames[name]);
            if (wasSections.TryGetValue(name, out var olds)) Handled("FRAME SECTION ASSIGNMENTS", olds);
            owned.Add(("Frame", name));
            Delete($"delete frame {name}", e => e.DeleteFrame(name));
        }

        // Areas and their sections.
        var wasAreas = ByKey(was, "CONNECTIVITY - AREA", "Area");
        var nowAreas = ByKey(now, "CONNECTIVITY - AREA", "Area");
        var wasAreaSections = ByKey(was, "AREA SECTION ASSIGNMENTS", "Area");
        var nowAreaSections = ByKey(now, "AREA SECTION ASSIGNMENTS", "Area");
        foreach (var (name, r) in nowAreas)
        {
            Handled("CONNECTIVITY - AREA", r);
            var section = nowAreaSections.TryGetValue(name, out var s) ? S(s, "Section") : "";
            if (s is not null) Handled("AREA SECTION ASSIGNMENTS", s);
            if (!wasAreas.TryGetValue(name, out var old))
            {
                var count = r.TryGetValue("NumJoints", out var nj) && int.TryParse(nj, out var n) ? n : r.Keys.Count(k => k.StartsWith("Joint", StringComparison.OrdinalIgnoreCase));
                var joints = Enumerable.Range(1, count).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).ToList();
                if (section.Length == 0 || joints.Any(j => j.Length == 0)) { No($"area {name}"); continue; }
                owned.Add(("Area", name));
                Do($"add area {name} on joints {string.Join(" ", joints)}, {section}", e => e.AddArea(joints, section, name));
                continue;
            }
            Handled("CONNECTIVITY - AREA", old);
            if (Row(old) != Row(r))
            {
                // Reverse (Edit > Reverse Area Local 3 Axes): the same corners in the other order, as SAP2000 does it with a
                // delete and an add of the same name (SdbEdits.ReverseArea, Model-B N09).
                List<string> Corners(Dictionary<string, string> x) => x.Where(kv => kv.Key.StartsWith("Joint", StringComparison.OrdinalIgnoreCase)).OrderBy(kv => int.TryParse(kv.Key[5..], out var k) ? k : 0).Select(kv => kv.Value).ToList();
                var (co, cn) = (Corners(old), Corners(r));
                var rest = Row(old.Where(kv => !kv.Key.StartsWith("Joint", StringComparison.OrdinalIgnoreCase)).ToDictionary()) == Row(r.Where(kv => !kv.Key.StartsWith("Joint", StringComparison.OrdinalIgnoreCase)).ToDictionary());
                var reversed = rest && co.Count == cn.Count && co.Count >= 3 && Enumerable.Range(0, co.Count).Any(shift => Enumerable.Range(0, co.Count).All(i => cn[i] == co[(shift - i + co.Count) % co.Count]));
                if (!reversed && (cn.Count < 3 || cn.Any(c => c.Length == 0))) { No($"a change to area {name}'s joints"); continue; }
                if (wasAreaSections.TryGetValue(name, out var oldsr)) Handled("AREA SECTION ASSIGNMENTS", oldsr);
                Do($"{(reversed ? "reverse" : "put on other joints")} area {name}", e => e.ReverseArea(name, cn));
                continue;
            }
            if (wasAreaSections.TryGetValue(name, out var olds)) Handled("AREA SECTION ASSIGNMENTS", olds);
            if (olds is not null && s is not null && Row(olds) != Row(s))
            {
                if (S(olds, "MatProp") != S(s, "MatProp") || section.Length == 0) Change("AREA SECTION ASSIGNMENTS", olds, s, $"area {name}: section assignment");
                else Do($"area {name}: section {section}", e => e.SetAreaSection(name, section));
            }
        }
        foreach (var name in wasAreas.Keys.Where(n => !nowAreas.ContainsKey(n)).OrderByDescending(n => n, Numeric))
        {
            Handled("CONNECTIVITY - AREA", wasAreas[name]);
            if (wasAreaSections.TryGetValue(name, out var olds)) Handled("AREA SECTION ASSIGNMENTS", olds);
            owned.Add(("Area", name));
            Delete($"delete area {name}", e => e.DeleteArea(name));
        }
        // Solids, their properties and edge constraints (sap-kinds-am S01 to S06, SAP2000 26.3, 2026-12-06: SdbEdits.Solids).
        var wasSolidProps = ByKey(was, "SOLID PROPERTY DEFINITIONS", "SolidProp");
        // One the Engine deleted: no save of it is known, so it is named not proven (one-file test, 2027-01-02).
        foreach (var (name, r) in wasSolidProps.Where(kv => !ByKey(now, "SOLID PROPERTY DEFINITIONS", "SolidProp").Keys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)))
        {
            Handled("SOLID PROPERTY DEFINITIONS", r);
            Delete($"delete solid property {name}", e => e.DeleteSolidProperty(name));
        }
        foreach (var (name, r) in ByKey(now, "SOLID PROPERTY DEFINITIONS", "SolidProp"))
        {
            Handled("SOLID PROPERTY DEFINITIONS", r);
            // SAP2000's names ignore case: SetProp("SOLID1") on a model with Solid1 sets that one, name and all (S01).
            var old = wasSolidProps.GetValueOrDefault(name) ?? wasSolidProps.FirstOrDefault(kv => kv.Key.Equals(name, StringComparison.OrdinalIgnoreCase)
                && !ByKey(now, "SOLID PROPERTY DEFINITIONS", "SolidProp").ContainsKey(kv.Key)).Value;
            if (old is not null) Handled("SOLID PROPERTY DEFINITIONS", old);
            if (old is not null && Row(old) == Row(r)) continue;
            var (material, colour) = (S(r, "Material"), S(r, "Color"));
            // An angle left out is SAP2000's default 0 (the solid kind of assign_sap_object_data sends none, rerun 2026-12-15).
            if (material.Length == 0) { No($"solid property {name} ({Row(r)})"); continue; }
            string[] angleKeys = ["MatAngleA", "MatAngleB", "MatAngleC"];
            double[]? angles = angleKeys.Any(k => S(r, k).Length > 0) ? angleKeys.Select(k => S(r, k).Length > 0 ? D(r, k) : 0).ToArray() : old is null ? new double[3] : null;
            bool? modes = S(r, "InComp") is { Length: > 0 } ic ? ic.Equals("Yes", StringComparison.OrdinalIgnoreCase) : old is null ? true : null;
            long c;
            try { c = colour.Length == 0 && old is not null ? Color(S(old, "Color")) : Color(colour.Length == 0 ? "Green" : colour); } catch (InvalidDataException) { No($"solid property {name}'s colour {colour}"); continue; }
            owned.Add(("SolidProp", name));
            DoSection($"{(old is null ? "add" : "set")} solid property {name} of {material}", e => e.SetSolidProperty(name, material, c, angles, modes));
        }
        var goneSoils = SoilProfiles(was, now, Handled, name => owned.Add(("SoilProName", name)), (what, e) => DoSection(what, e), No);
        var wasSolids = ByKey(was, "CONNECTIVITY - SOLID", "Solid");
        var nowSolids = ByKey(now, "CONNECTIVITY - SOLID", "Solid");
        var wasSolidAssigns = ByKey(was, "SOLID PROPERTY ASSIGNMENTS", "Solid");
        var nowSolidAssigns = ByKey(now, "SOLID PROPERTY ASSIGNMENTS", "Solid");
        var wasEdges = ByKey(was, "SOLID EDGE CONSTRAINT ASSIGNMENTS", "Solid");
        var nowEdges = ByKey(now, "SOLID EDGE CONSTRAINT ASSIGNMENTS", "Solid");
        foreach (var (name, r) in nowSolids)
        {
            Handled("CONNECTIVITY - SOLID", r);
            var prop = nowSolidAssigns.TryGetValue(name, out var pa) ? S(pa, "SolidProp") : "";
            if (pa is not null) Handled("SOLID PROPERTY ASSIGNMENTS", pa);
            var edge = nowEdges.TryGetValue(name, out var ea) && Yes(ea, "Constrained");
            if (ea is not null) Handled("SOLID EDGE CONSTRAINT ASSIGNMENTS", ea);
            if (!wasSolids.TryGetValue(name, out var old))
            {
                var joints = Enumerable.Range(1, 8).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).ToList();
                if (prop.Length == 0 || joints.Any(j => j.Length == 0)) { No($"solid {name}"); continue; }
                owned.Add(("Solid", name));
                Do($"add solid {name} on joints {string.Join(" ", joints)}, {prop}", e => e.AddSolid(joints, prop, name));
                if (edge) Do($"solid {name}: edge constraint", e => e.SetSolidEdgeConstraint(name, true));
                continue;
            }
            Handled("CONNECTIVITY - SOLID", old);
            if (wasSolidAssigns.TryGetValue(name, out var olda)) Handled("SOLID PROPERTY ASSIGNMENTS", olda);
            var wasEdge = wasEdges.TryGetValue(name, out var olde) && Yes(olde, "Constrained");
            if (olde is not null) Handled("SOLID EDGE CONSTRAINT ASSIGNMENTS", olde);
            if (Row(old.Where(kv => kv.Key != "GUID").ToDictionary()) != Row(r.Where(kv => kv.Key != "GUID").ToDictionary()))
            {
                // Switch Faces gives the same eight joints in another order (P22c, P22d, SAP2000 26.3, 2026-12-17).
                var was8 = Enumerable.Range(1, 8).Select(k => S(old, "Joint" + k.ToString(CultureInfo.InvariantCulture))).ToList();
                var now8 = Enumerable.Range(1, 8).Select(k => S(r, "Joint" + k.ToString(CultureInfo.InvariantCulture))).ToList();
                if (now8.Any(j => j.Length == 0)) { No($"a change to solid {name}'s joints"); continue; }
                Do($"solid {name}: corners {string.Join(" ", now8)}", e => e.SetSolidJoints(name, now8));
            }
            // A solid's property changed on a solid the file has: P20b (SAP2000 26.3, 2026-12-16) is P19b with SolidObj.SetProperty
            // CPM-S1 from CPM-SOL to CPM-SOL2, the solid's property number its only change.
            if (olda is not null && pa is not null && S(olda, "SolidProp") != prop)
                Do($"solid {name}: property {prop}", e => e.SetSolidPropertyOf(name, prop));
            if (wasEdge != edge) Do($"solid {name}: edge constraint {(edge ? "on" : "off")}", e => e.SetSolidEdgeConstraint(name, edge));
        }
        // Surface springs (P22b, SAP2000 26.3, 2026-12-17; every other kind as an area's, 2027-01-02): a solid's are set together, after the solid is there.
        var wasSprings = T(was, "SOLID SPRING ASSIGNMENTS").GroupBy(x => S(x, "Solid")).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var nowSprings = T(now, "SOLID SPRING ASSIGNMENTS").GroupBy(x => S(x, "Solid")).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        foreach (var name in nowSprings.Keys.Union(wasSprings.Keys).Order(StringComparer.Ordinal))
        {
            var rows = nowSprings.GetValueOrDefault(name) ?? [];
            var had = wasSprings.GetValueOrDefault(name) ?? [];
            foreach (var x in rows.Concat(had)) Handled("SOLID SPRING ASSIGNMENTS", x);
            if (rows.Select(Row).SequenceEqual(had.Select(Row))) continue;
            if (!nowSolids.ContainsKey(name)) continue;
            Do($"solid {name}: {(rows.Count == 0 ? "take off its surface springs" : string.Join(", ", rows.Select(x => $"spring {string.Join(" ", x.Where(kv => kv.Key != "Solid" && kv.Value.Length > 0).Select(kv => kv.Value))}")))}", e => e.SetSolidSprings(name, rows));
        }
        foreach (var name in wasSolids.Keys.Where(n => !nowSolids.ContainsKey(n)).OrderByDescending(n => n, Numeric))
        {
            Handled("CONNECTIVITY - SOLID", wasSolids[name]);
            if (wasSolidAssigns.TryGetValue(name, out var olda)) Handled("SOLID PROPERTY ASSIGNMENTS", olda);
            if (wasEdges.TryGetValue(name, out var olde)) Handled("SOLID EDGE CONSTRAINT ASSIGNMENTS", olde);
            owned.Add(("Solid", name));
            Delete($"delete solid {name}", e => e.DeleteSolid(name));
        }
        // Links before the joints they join (Y3a, 2026-12-23: L1 of X4a, with another link after it).
        var linksLeft = ByKey(now, "CONNECTIVITY - LINK", "Link");
        var goneLinks = ByKey(was, "CONNECTIVITY - LINK", "Link").Keys.Where(n => n.Length > 0 && !linksLeft.ContainsKey(n)).ToHashSet(StringComparer.Ordinal);
        foreach (var name in goneLinks)
        {
            owned.Add(("Link", name));
            foreach (var t in was.Keys.Where(k => k.Equals("CONNECTIVITY - LINK", StringComparison.OrdinalIgnoreCase) || k.StartsWith("LINK ", StringComparison.OrdinalIgnoreCase) && !k.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase) && !k.StartsWith("LINK FREQUENCY", StringComparison.OrdinalIgnoreCase)).ToList())
                foreach (var x in T(was, t).Where(x => S(x, "Link") == name)) Handled(t, x);
            Delete($"delete link {name}", e => e.DeleteLink(name));
        }
        // Cables before the joints: a cable takes the joints made with it, as a frame does.
        var wasCablesDrawn = ByKey(was, "CONNECTIVITY - CABLE", "Cable");
        var nowCablesDrawn = ByKey(now, "CONNECTIVITY - CABLE", "Cable");
        foreach (var name in wasCablesDrawn.Keys.Where(n => !nowCablesDrawn.ContainsKey(n)))
        {
            Handled("CONNECTIVITY - CABLE", wasCablesDrawn[name]);
            foreach (var t in new[] { "CABLE SECTION ASSIGNMENTS", "CABLE SHAPE DATA", "CABLE OUTPUT STATION ASSIGNMENTS" })
                foreach (var x in T(was, t).Where(x => S(x, "Cable") == name)) Handled(t, x);
            owned.Add(("Cable", name)); owned.Add(("Frame", name)); // its loads and assigns go with it, as a frame's
            Delete($"delete cable {name}", e => e.DeleteFrame(name));
        }
        // A tendon is a frame in the file too, so it goes as one does. No save of one deleted in SAP2000 has been seen (2026-12-23).
        var nowTendonsDrawn = ByKey(now, "CONNECTIVITY - TENDON", "Tendon");
        foreach (var name in ByKey(was, "CONNECTIVITY - TENDON", "Tendon").Keys.Where(n => n.Length > 0 && !nowTendonsDrawn.ContainsKey(n)))
        {
            foreach (var (t, rows) in was) foreach (var x in rows) if (S(x, "Tendon") == name) Handled(t, x);
            owned.Add(("Tendon", name)); owned.Add(("Frame", name));
            Delete($"delete tendon {name}", e => e.DeleteTendon(name));
        }
        // Generalized displacements: those of a joint that goes lose it first; what is new or changed goes in when every joint is there (below).
        static bool SameTerms(List<Dictionary<string, string>> a, List<Dictionary<string, string>> b) => a.Count == b.Count && a.Zip(b).All(x => Row(x.First) == Row(x.Second));
        var (genWas, genNow) = (new[] { SdbEdits.GeneralizedTranslation, SdbEdits.GeneralizedRotation }.Select(t => T(was, t).ToList()).ToArray(), new[] { SdbEdits.GeneralizedTranslation, SdbEdits.GeneralizedRotation }.Select(t => T(now, t).ToList()).ToArray());
        var genChanged = !SameTerms(genWas[0], genNow[0]) || !SameTerms(genWas[1], genNow[1]);
        if (genChanged)
        {
            for (var k = 0; k < 2; k++) foreach (var x in genWas[k].Concat(genNow[k])) Handled(k == 0 ? SdbEdits.GeneralizedTranslation : SdbEdits.GeneralizedRotation, x);
            if (genWas.Any(g => g.Exists(x => !nowJoints.ContainsKey(S(x, "Joint")))))
            {
                var left = genWas.Select(g => g.Where(x => nowJoints.ContainsKey(S(x, "Joint"))).ToList()).ToArray();
                Delete("generalized displacements without the deleted joints", e => e.SetGeneralizedDisplacements(left[0], left[1]));
            }
        }
        foreach (var name in wasJoints.Keys.Where(n => !nowJoints.ContainsKey(n)).OrderByDescending(n => n, Numeric))
        {
            Handled("JOINT COORDINATES", wasJoints[name]);
            owned.Add(("Joint", name));
            // SAP2000 deletes a joint left with nothing connected when it deletes the frame or area (the writer does the same).
            Delete($"delete joint {name}", e => { if (Has(e, "JOINT COORDINATES", "Joint", name)) e.DeleteJoint(name); });
        }

        // Joint restraints.
        var wasRestraints = ByKey(was, "JOINT RESTRAINT ASSIGNMENTS", "Joint");
        var nowRestraints = ByKey(now, "JOINT RESTRAINT ASSIGNMENTS", "Joint");
        string[] dofs = ["U1", "U2", "U3", "R1", "R2", "R3"];
        foreach (var joint in wasRestraints.Keys.Union(nowRestraints.Keys))
        {
            var a = wasRestraints.GetValueOrDefault(joint);
            var b = nowRestraints.GetValueOrDefault(joint);
            if (a is not null) Handled("JOINT RESTRAINT ASSIGNMENTS", a);
            if (b is not null) Handled("JOINT RESTRAINT ASSIGNMENTS", b);
            if (a is not null && b is not null && Row(a) == Row(b)) continue;
            var set = dofs.Select(d => b is not null && Yes(b, d)).ToArray();
            Do($"joint {joint}: restraint {string.Join(" ", dofs.Where((_, i) => set[i]).DefaultIfEmpty("none"))}", e => e.SetRestraint(joint, set));
        }

        // Frame local axes, modifiers and releases.
        foreach (var (table, what) in new[] { ("FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL", "local axis angle"), ("FRAME PROPERTY MODIFIERS", "modifiers"), ("FRAME RELEASE ASSIGNMENTS 1 - GENERAL", "releases") })
        {
            var a = ByKey(was, table, "Frame");
            var b = ByKey(now, table, "Frame");
            foreach (var frame in a.Keys.Union(b.Keys))
            {
                var ra = a.GetValueOrDefault(frame);
                var rb = b.GetValueOrDefault(frame);
                if (ra is not null) Handled(table, ra);
                if (rb is not null) Handled(table, rb);
                if (ra is not null && rb is not null && Row(ra) == Row(rb)) continue;
                // A deleted frame takes its row with it: SAP2000 deletes it with the frame (S00 define_stories and
                // align_joints redraw the moved frames under new labels, button test qc-1715, 2026-12-06).
                if (rb is null && owned.Contains(("Frame", frame))) continue;
                // A new frame's are set once the plan has added it (a brace drawn pinned, every-command test 2026-12-06).
                // Releases taken off are x045's change the other way: the six numbers are 0 again, as the base has them.
                if (rb is null && what is not ("local axis angle" or "modifiers")) { Do($"frame {frame}: releases none", e => e.SetFrameReleases(frame, new bool[6], new bool[6])); continue; }
                if (rb is null && what == "local axis angle") { Do($"frame {frame}: local axis angle 0", e => e.SetFrameLocalAngle(frame, 0)); continue; }
                if (rb is null) { No($"frame {frame}: {what} taken off"); continue; }
                switch (what)
                {
                    case "local axis angle":
                        var angle = D(rb, "Angle");
                        Do($"frame {frame}: local axis angle {N(angle)}", e => e.SetFrameLocalAngle(frame, angle));
                        break;
                    case "modifiers":
                        var mods = new[] { "AMod", "AS2Mod", "AS3Mod", "JMod", "I22Mod", "I33Mod", "MassMod", "WeightMod" }.Select(k => rb.ContainsKey(k) ? D(rb, k) : 1).ToArray();
                        Do($"frame {frame}: modifiers {string.Join(" ", mods.Select(N))}", e => e.SetFrameModifiers(frame, mods));
                        break;
                    default:
                        var i = new[] { "PI", "V2I", "V3I", "TI", "M2I", "M3I" }.Select(k => Yes(rb, k)).ToArray();
                        var j = new[] { "PJ", "V2J", "V3J", "TJ", "M2J", "M3J" }.Select(k => Yes(rb, k)).ToArray();
                        Do($"frame {frame}: releases", e => e.SetFrameReleases(frame, i, j));
                        break;
                }
            }
        }

        // File > Modify/Show Project Information: each item whose text changed (PI1, 2026-12-23).
        {
            const string table = "PROJECT INFORMATION";
            var a = ByKey(was, table, "Item");
            // The user's own rows are written as one list, when any of them changed, came or went (PI2).
            List<Dictionary<string, string>> Own(Dictionary<string, List<Dictionary<string, string>>> t) =>
                (t.GetValueOrDefault(table) ?? []).Where(r => !ProjectInformation.SapItems.Contains(S(r, "Item"), StringComparer.OrdinalIgnoreCase)).ToList();
            var (ownWas, ownNow) = (Own(was), Own(now));
            foreach (var r in ownWas.Concat(ownNow)) Handled(table, r);
            if (now.ContainsKey(table) && !ownWas.Select(Row).SequenceEqual(ownNow.Select(Row)))
                Do("project information rows of the user's own", e => e.SetProjectInfoOwn(ownNow.Select(r => (S(r, "Item"), S(r, "Data"))).ToList()));
            foreach (var (item, r) in ByKey(now, table, "Item").Where(kv => !ownNow.Contains(kv.Value)))
            {
                var old = a.GetValueOrDefault(item);
                Handled(table, r); if (old is not null) Handled(table, old);
                var text = S(r, "Data");
                if (text != (old is null ? "" : S(old, "Data"))) Do($"project information {item}", e => e.SetProjectInfo(item, text));
            }
        }

        // The springs of partly fixed releases (X1c, 2026-12-22), after the releases they belong to.
        {
            const string table = "FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY";
            var a = ByKey(was, table, "Frame");
            var b = ByKey(now, table, "Frame");
            foreach (var frame in a.Keys.Union(b.Keys))
            {
                var (ra, rb) = (a.GetValueOrDefault(frame), b.GetValueOrDefault(frame));
                if (ra is not null) Handled(table, ra);
                if (rb is not null) Handled(table, rb);
                if (ra is not null && rb is not null && Row(ra) == Row(rb) || rb is null && owned.Contains(("Frame", frame))) continue;
                double[] End(string end) => [.. new[] { "P", "V2", "V3", "T", "M2", "M3" }.Select(k => rb is null || S(rb, k + end).Length == 0 ? 0 : D(rb, k + end))];
                var (i, j) = (End("I"), End("J"));
                Do($"frame {frame}: release springs {string.Join(" ", i.Select(N))} at I, {string.Join(" ", j.Select(N))} at J", e => e.SetFrameFixity(frame, i, j));
            }
        }

        // Distributed frame loads and uniform area loads: new ones (in any pattern).
        foreach (var (table, kind) in new[] { ("FRAME LOADS - DISTRIBUTED", "frame"), ("AREA LOADS - UNIFORM", "area") })
        {
            var (gone, added) = Diff(T(was, table), T(now, table));
            foreach (var r in gone)
            {
                var on = S(r, kind == "frame" ? "Frame" : "Area");
                if (owned.Contains((kind == "frame" ? "Frame" : "Area", on))) continue;
                double[] had = kind == "area" ? [D(r, "UnifLoad")] : [D(r, S(r, "Type") == "Moment" ? "MOverLA" : "FOverLA"), D(r, S(r, "Type") == "Moment" ? "MOverLB" : "FOverLB"), D(r, "RelDistA"), D(r, "RelDistB")];
                long? way = Directions.TryGetValue(S(r, "Dir"), out var w) ? w : null;
                Do($"{kind} {on}: take off {string.Join(" to ", had.Take(2).Select(N))} {S(r, "Dir")} in {S(r, "LoadPat")}", e => e.DeleteLoad(table, on, S(r, "LoadPat"), way, had));
            }
            foreach (var r in added)
            {
                Handled(table, r);
                var obj = S(r, kind == "frame" ? "Frame" : "Area");
                var pattern = S(r, "LoadPat");
                if (!Directions.TryGetValue(S(r, "Dir"), out var dir) || (dir <= 3) != (S(r, "CoordSys") == "Local")) { No($"{kind} {obj}: load {Row(r)}"); continue; }
                if (kind == "frame")
                {
                    if (S(r, "DistType") != "RelDist" || S(r, "Type") is not ("Force" or "Moment")) { No($"frame {obj}: load {Row(r)}"); continue; }
                    var moment = S(r, "Type") == "Moment"; // a line moment's values are MOverLA and MOverLB (sap-vars v049)
                    string Per(string end) => moment && S(r, "MOverL" + end).Length > 0 ? "MOverL" + end : "FOverL" + end;
                    var (a, b, ra, rb) = (D(r, Per("A")), D(r, Per("B")), D(r, "RelDistA"), D(r, "RelDistB"));
                    Do($"frame {obj}: {N(a)} to {N(b)} {S(r, "Dir")} in {pattern}", e => e.AddFrameLoad(obj, pattern, a, b, ra, rb, dir, moment, S(r, "CoordSys") == "Local" ? "GLOBAL" : S(r, "CoordSys")));
                }
                else
                {
                    // Directions 1 to 3 are along the area's local axes (CoordSys Local), the rest in the system named
                    // (sap-cmd2 D07 to D12, 2026-12-06); AddAreaLoad refuses what no save showed.
                    var v = D(r, "UnifLoad");
                    var system = S(r, "CoordSys");
                    if ((dir is 1 or 2 or 3) != (system == "Local")) { No($"area {obj}: load {Row(r)}"); continue; }
                    Do($"area {obj}: {N(v)} {S(r, "Dir")} in {pattern}", e => e.AddAreaLoad(obj, pattern, v, dir, system == "Local" ? "GLOBAL" : system));
                }
            }
        }

        // A new linear static case with its own loads (not the case a new pattern brings): SdbEdits.AddStaticCase. Before
        // the combinations, which may take it in the same save (Underground Concrete's COMB1 of SELF, 2027-01-01).
        var casesInFile = ByKey(was, "LOAD CASE DEFINITIONS", "Case").Keys.ToHashSet(StringComparer.Ordinal);
        var newPatterns = addedPatterns.ToHashSet(StringComparer.Ordinal);
        foreach (var (name, r) in ByKey(now, "LOAD CASE DEFINITIONS", "Case").Where(kv => !casesInFile.Contains(kv.Key) && S(kv.Value, "Type") == "LinStatic" && !newPatterns.Contains(kv.Key)))
        {
            var rows = T(now, "CASE - STATIC 1 - LOAD ASSIGNMENTS").Where(x => S(x, "Case") == name).ToList();
            Handled("LOAD CASE DEFINITIONS", r);
            if (rows.Count == 0 || rows.Any(x => S(x, "LoadType") != "Load pattern")) { No($"linear static case {name} ({Row(r)})"); continue; }
            rows.ForEach(x => Handled("CASE - STATIC 1 - LOAD ASSIGNMENTS", x));
            owned.Add(("Case", name));
            var loads = rows.Select(x => (S(x, "LoadName"), D(x, "LoadSF"))).ToList();
            Do($"add linear static case {name}: {string.Join(", ", loads.Select(l => N(l.Item2) + " " + l.Item1))}", e => e.AddOwnStaticCase(name, loads));
        }
        // Combinations: new ones (linear or envelope), deleted ones.
        var wasCombos = T(was, "COMBINATION DEFINITIONS").GroupBy(r => S(r, "ComboName")).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var nowCombos = T(now, "COMBINATION DEFINITIONS").GroupBy(r => S(r, "ComboName")).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var comboNames = wasCombos.Keys.Union(nowCombos.Keys).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, rows) in nowCombos)
        {
            if (wasCombos.TryGetValue(name, out var old))
            {
                // Entries naming a deleted combination: DeleteCombination takes them out of this one itself.
                static string Entries(IEnumerable<Dictionary<string, string>> rs) => string.Join("\n", rs.Select(r => S(r, "CaseName") + "|" + S(r, "ScaleFactor")));
                var kept = old.Where(r => !(wasCombos.ContainsKey(S(r, "CaseName")) && !nowCombos.ContainsKey(S(r, "CaseName")))).ToList();
                var same = string.Join("\n", old.Select(Row)) == string.Join("\n", rows.Select(Row))
                    || kept.Count < old.Count && kept.Count == rows.Count && Entries(kept) == Entries(rows) && Head(old) == Head(rows);
                static string Head(List<Dictionary<string, string>> rs) => S(rs.FirstOrDefault(r => S(r, "ComboType") != "") ?? [], "ComboType") is { Length: > 0 } t ? t : "Linear Add";
                // Rows are compared without their notes, so a combination's note changed alone was left out without a word (2026-12-31).
                if (same && (kept.Count < old.Count || S(old[0], "Notes") == S(rows[0], "Notes"))) continue;
                // A combination given new cases or combinations (the first row's options unchanged): a linear one's is Convert Combos to Nonlinear
                // Cases when its one entry is a new nonlinear static case at 1 (sap-kind-cd N02, N03), else its new list.
                var entriesNow = rows.Select(r => (S(r, "CaseName"), D(r, "ScaleFactor"))).ToList();
                var caseNamesNow = ByKey(now, "LOAD CASE DEFINITIONS", "Case");
                var caseNamesWas = ByKey(was, "LOAD CASE DEFINITIONS", "Case");
                // Another type, design use, automatic design flag or notes (SdbEdits.SetCombinationType, SetCombinationOption), after its entries.
                var typeNow = Array.FindIndex(SdbEdits.ComboTypes, x => x.Equals(Head(rows), StringComparison.OrdinalIgnoreCase));
                if (typeNow < 0) { No($"combination {name} ({Head(rows)})"); continue; }
                var retyped = !Head(old).Equals(Head(rows), StringComparison.OrdinalIgnoreCase);
                var options = ComboOptions.Where(k => !SameOption(S(old[0], k), S(rows[0], k))).Select(k => (Field: k, Value: S(rows[0], k))).ToList();
                if (retyped || options.Count > 0)
                {
                    var changedCombo = name;
                    if (Entries(kept) != Entries(rows)) Do($"combination {name}: {string.Join(", ", entriesNow.Select(x => N(x.Item2) + " " + x.Item1))}", e => e.SetCombinationEntries(changedCombo, [.. entriesNow.Select(x => (x.Item1, comboNames.Contains(x.Item1), x.Item2))]));
                    if (retyped) Do($"combination {name}: {Head(old)} -> {Head(rows)}", e => e.SetCombinationType(changedCombo, typeNow));
                    foreach (var (field, value) in options) Do($"combination {name}: {field} {(value.Length > 0 ? value : "none")}", e => e.SetCombinationOption(changedCombo, field, value));
                    continue;
                }
                if (Head(old) == "Linear Add" && entriesNow is [(var nl, 1.0)] && !caseNamesWas.ContainsKey(nl) && caseNamesNow.TryGetValue(nl, out var nlDef) && S(nlDef, "Type").Equals("NonStatic", StringComparison.OrdinalIgnoreCase))
                {
                    if (NonlinearStatic(now, nl, out var nlMonitor) is not { } nlLoads) { No($"nonlinear static case {nl} ({Row(nlDef)})"); continue; }
                    NonlinearRows(now, nl).ForEach(x => Handled(x.Table, x.Row));
                    owned.Add(("Case", nl)); owned.Add(("LCName", nl));
                    var combo = name;
                    Do($"convert combination {combo} to the nonlinear static case {nl}: {string.Join(", ", nlLoads.Select(l => N(l.Factor) + " " + l.Pattern))}", e => e.ConvertComboToNonlinear(combo, nl, nlLoads, nlMonitor));
                    continue;
                }
                var comboName = name;
                Do($"combination {comboName}: {string.Join(", ", entriesNow.Select(x => N(x.Item2) + " " + x.Item1))}", e => e.SetCombinationEntries(comboName, [.. entriesNow.Select(x => (x.Item1, comboNames.Contains(x.Item1), x.Item2))]));
                continue;
            }
            var type = S(rows[0], "ComboType");
            var entries = rows.Select(r => (S(r, "CaseName"), comboNames.Contains(S(r, "CaseName")), D(r, "ScaleFactor"))).ToList();
            if (Array.FindIndex(SdbEdits.ComboTypes, x => x.Equals(type, StringComparison.OrdinalIgnoreCase)) is var number && number < 0) { No($"combination {name} ({type})"); continue; }
            var given = ComboOptions.Where(k => !SameOption(S(rows[0], k), "")).Select(k => (Field: k, Value: S(rows[0], k))).ToList();
            Do($"add combination {name}{string.Concat(given.Select(g => $", {g.Field} {g.Value}"))}", e =>
            {
                e.AddCombination(name, number, entries);
                foreach (var (field, value) in given) e.SetCombinationOption(name, field, value);
                if (given.Exists(g => g.Field == "AutoDesign")) e.SetCombinationMade(name);
            });
        }
        foreach (var name in wasCombos.Keys.Where(n => !nowCombos.ContainsKey(n))) Delete($"delete combination {name}", e => e.DeleteCombination(name));
        foreach (var r in T(was, "COMBINATION DEFINITIONS").Concat(T(now, "COMBINATION DEFINITIONS"))) Handled("COMBINATION DEFINITIONS", r);


        // One-row-per-object assignments: a new or changed row is the writer's call for it.
        void Each(string table, string key, Func<Dictionary<string, string>, string?> step)
        {
            var a = ByKey(was, table, key);
            foreach (var (name, r) in ByKey(now, table, key))
            {
                Handled(table, r);
                if (a.TryGetValue(name, out var old)) { Handled(table, old); if (Row(old) == Row(r)) continue; }
                // A row that says only what the object has anyway (a centroid insertion point with no record in the file:
                // SAP2000's export of a model with one set gives such a row for every other frame, sap-cmd C09a) is no edit.
                else if (Plain(table, r)) continue;
                if (step(r) is { } why) No($"{table} {name}: {why}");
            }
            var kept = ByKey(now, table, key);
            foreach (var (name, old) in a.Where(kv => !kept.ContainsKey(kv.Key)))
            {
                Handled(table, old);
                if (owned.Contains((key, name)) || Plain(table, old)) continue;
                // A frame back at the centroid with no joint offsets has no row to show (sap-cmd C12: SAP2000 keeps the record
                // and sets the cardinal point to 10).
                if (table.Equals("FRAME INSERTION POINT ASSIGNMENTS", StringComparison.OrdinalIgnoreCase)
                    && step(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [key] = name, ["CardinalPt"] = "10" }) is null) continue;
                No($"taking off {table} of {name}");
            }
        }
        double[] Values(Dictionary<string, string> r, params string[] keys) => keys.Select(k => r.ContainsKey(k) ? D(r, k) : 0).ToArray();
        // Added mass along frames (Q3a, 2026-12-23) and cables, and a cable's modifiers: a row, or none, for each.
        foreach (var kind in new[] { "Frame", "Cable" })
        {
            var masses = kind.ToUpperInvariant() + " ADDED MASS ASSIGNMENTS";
            foreach (var (table, isMass) in kind == "Cable" ? [(masses, true), ("CABLE PROPERTY MODIFIERS", false)] : new[] { (masses, true) })
            {
                var (a, b) = (ByKey(was, table, "Frame"), ByKey(now, table, "Frame"));
                foreach (var name in a.Keys.Union(b.Keys))
                {
                    var (ra, rb) = (a.GetValueOrDefault(name), b.GetValueOrDefault(name));
                    foreach (var r in new[] { ra, rb }) if (r is not null) Handled(table, r);
                    if (ra is not null && rb is not null && Row(ra) == Row(rb) || rb is null && owned.Contains((kind, name))) continue;
                    double Mod(string k) => rb is not null && S(rb, k).Length > 0 ? D(rb, k) : 1;
                    if (isMass) Do($"{kind.ToLowerInvariant()} {name}: added mass {(rb is null ? "none" : S(rb, "MassPerLen"))}", e => { e.SetFrameMass(name, rb is null ? null : D(rb, "MassPerLen")); });
                    else if (rb is null) No($"cable {name}: modifiers taken off");
                    else Do($"cable {name}: modifiers {N(Mod("AMod"))} {N(Mod("MassMod"))} {N(Mod("WeightMod"))}", e => { e.SetCableModifiers(name, Mod("AMod"), Mod("MassMod"), Mod("WeightMod")); });
                }
            }
        }
        Each("FRAME INSERTION POINT ASSIGNMENTS", "Frame", r =>
        {
            if (!int.TryParse(S(r, "CardinalPt").Split(' ')[0], out var c)) return Row(r);
            var (offI, offJ) = (Of("I"), Of("J"));
            double[] Of(string end) => [.. new[] { "X", "Y", "Z" }.Select(k => S(r, "JtOffset" + k + end).Length > 0 ? D(r, "JtOffset" + k + end) : 0)];
            var (f, sys, stiff) = (S(r, "Frame"), S(r, "CoordSys") is { Length: > 0 } given ? given : "Local", !S(r, "Transform").Equals("No", StringComparison.OrdinalIgnoreCase));
            Do($"frame {f}: insertion point {c}{(offI.Concat(offJ).Any(v => v != 0) ? " with its joint offsets" : "")}", e => e.SetFrameInsertionPoint(f, c, offI, offJ, sys, stiff, Yes(r, "Mirror2"), Yes(r, "Mirror3"))); return null;
        });
        // Assign > Frame > Hinges, User Defined at a relative distance (P12, SdbEdits.AssignUserHinge); the distribution row
        // (table 00) says only "User Defined", as SAP2000 exports it, and goes with it. Done after the hinge properties.
        var hingeAssigns = new List<(string, Action<SdbEdits>)>();
        // One row per hinge, so a frame has as many as it has hinges: those it had stay first, and the new ones go on after them.
        const string userHinges = "FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES";
        var hadHinges = T(was, userHinges).GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var hingesNow = T(now, userHinges).GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        foreach (var f in hadHinges.Keys.Concat(hingesNow.Keys).Distinct(StringComparer.Ordinal))
        {
            var (before, after) = (hadHinges.GetValueOrDefault(f) ?? [], hingesNow.GetValueOrDefault(f) ?? []);
            foreach (var r in before.Concat(after)) Handled(userHinges, r);
            var left = after.ToList();
            var gone = before.Where(b => left.FindIndex(r => Row(r) == Row(b)) is var at && (at < 0 || !Take(at))).ToList();
            bool Take(int at) { left.RemoveAt(at); return true; }
            if (gone.Count > 0)
            {
                if (after.Count == 0 && owned.Contains(("Frame", f))) continue;
                hingeAssigns.Add(($"frame {f}: {gone.Count} of its hinges changed or taken off", e => e.ClearUserHinges(f)));
                left = after;
            }
            foreach (var r in left)
            {
                var (kind, over) = (Array.IndexOf(SdbEdits.HingeEnds, S(r, "DistType")), Math.Max(1, Array.IndexOf(SdbEdits.HingeLengths, S(r, "LenOWType"))));
                if (S(r, "HgeDistrTyp") != "User Defined" || kind < 1) { No($"{userHinges} {f}: {Row(r)}"); continue; }
                double Of(string k) => S(r, k).Length > 0 ? D(r, k) : 0;
                var h = S(r, "AssignProp");
                var at = new SdbEdits.HingeAt(kind, Of(kind == 1 ? "RelDist" : "DistFromEnd"), over, over == 1 ? 0 : Of(over == 2 ? "LenOWAbs" : "LenOWRel"), !S(r, "SaveFibResp").Equals("No", StringComparison.OrdinalIgnoreCase));
                hingeAssigns.Add(($"frame {f}: hinge {h} at {(kind == 1 ? "relative distance " : "")}{N(at.Distance)}{(kind == 1 ? "" : kind == 2 ? " from the I-end" : " from the J-end")}", e => e.AssignUserHinge(f, h, at)));
            }
        }
        // Automatic hinges and the spread of a frame's hinges (HA1 and HA2, 2026-12-24): a frame whose rows changed has them all given again.
        {
            ILookup<string, (string Table, Dictionary<string, string> Row)> Auto(Dictionary<string, List<Dictionary<string, string>>> tables) => SdbAutoHinge.Tables.SelectMany(t => T(tables, t).Select(r => (t, r))).ToLookup(x => S(x.r, "Frame"), StringComparer.Ordinal);
            var (before, after) = (Auto(was), Auto(now));
            var (spreadWas, spreadNow) = (ByKey(was, SdbHingeSpread.Table, "Frame"), ByKey(now, SdbHingeSpread.Table, "Frame"));
            foreach (var r in spreadWas.Values.Concat(spreadNow.Values)) Handled(SdbHingeSpread.Table, r);
            static string Said((string Table, Dictionary<string, string> Row) x) => x.Table + " " + Row(x.Row);
            foreach (var f in before.Select(g => g.Key).Union(after.Select(g => g.Key)).Union(spreadWas.Keys).Union(spreadNow.Keys))
            {
                foreach (var (table, r) in before[f].Concat(after[f])) Handled(table, r);
                var (a, b) = (spreadWas.GetValueOrDefault(f), spreadNow.GetValueOrDefault(f));
                var same = before[f].Select(Said).SequenceEqual(after[f].Select(Said));
                if (same && (a is null ? "" : Row(a)) == (b is null ? "" : Row(b)) || b is null && !after[f].Any() && owned.Contains(("Frame", f))) continue;
                var why = "";
                var spread = b is null ? new SdbHingeSpread(1) : SdbHingeSpread.Read(b, out why);
                if (spread is null) { No($"frame {f}: a hinge distribution: {why}"); continue; }
                if (hingesNow.ContainsKey(f) || hadHinges.ContainsKey(f) && !after[f].Any())
                {
                    // Hinges given by a property are placed one by one, and their own steps set that.
                    if (after[f].Any()) No($"frame {f}: a hinge given by a property and an automatic one on one frame, which no save shows");
                    else if (hingesNow.ContainsKey(f) && !spread.Placed) No($"frame {f}: hinges given by a property, spread as {S(b!, "HgeDistrTyp")}, which no save shows");
                    else if (before[f].Any()) hingeAssigns.Insert(0, ($"frame {f}: its automatic hinges taken off", e => e.SetAutoHinges(f, new SdbHingeSpread(1), [])));
                    // Its property's hinges taken off, and a spread given with none (Assign > Frame > Hinges, line 1031 of the 0.5.3 test): it was left out.
                    if (!hingesNow.ContainsKey(f) && b is not null && !spread.Placed) hingeAssigns.Add(($"frame {f}: hinge distribution {string.Join(" ", spread.Row().Select(x => x.Value))}", e => e.SetHingeSpread(f, spread)));
                    continue;
                }
                var hinges = new List<SdbAutoHinge>();
                foreach (var (table, r) in after[f])
                    if (SdbAutoHinge.Read(table, r, "", out why) is { } h) hinges.Add(h); else { No($"frame {f}: {table}: {why}"); break; }
                if (hinges.Count < after[f].Count()) continue;
                if (hinges.Count == 0 && !before[f].Any()) { if (!spread.Placed) hingeAssigns.Add(($"frame {f}: hinge distribution {string.Join(" ", spread.Row().Select(x => x.Value))}", e => e.SetHingeSpread(f, spread))); continue; }
                if (hinges.Count == 0 && spread.Placed) spread = new SdbHingeSpread(1);
                hingeAssigns.Add((hinges.Count == 0 ? $"frame {f}: its automatic hinges taken off" : $"frame {f}: {string.Join(", ", hinges.Select(h => h.Table[(h.Table.IndexOf(" - ", StringComparison.Ordinal) + 3)..].ToLowerInvariant()).Distinct())} hinge{(hinges.Count > 1 ? "s" : "")}", e => e.SetAutoHinges(f, spread, hinges)));
            }
        }
        var hingedNow = HingedFrames(now);
        // Hinge overwrites (HO1 to HO5, 2026-12-23), after the hinges: a frame with none has no row in SAP2000. A row taken off is SAP2000's defaults.
        {
            const string t = "FRAME HINGE ASSIGNS 09 - HINGE OVERWRITES";
            var (before, after) = (ByKey(was, t, "Frame"), ByKey(now, t, "Frame"));
            foreach (var f in before.Keys.Union(after.Keys))
            {
                var (a, b) = (before.GetValueOrDefault(f), after.GetValueOrDefault(f));
                foreach (var r in new[] { a, b }) if (r is not null) Handled(t, r);
                if (a is not null && b is not null && Row(a) == Row(b) || b is null && (owned.Contains(("Frame", f)) || !hingedNow.Contains(f))) continue;
                var x = b ?? HingeOverwriteDefaults(f);
                bool divide = Yes(x, "AutoDivide"), noDrop = Yes(x, "NoLoadDrop");
                double? length = divide && S(x, "RelLength").Length > 0 ? D(x, "RelLength") : null, ratio = !noDrop && S(x, "LimNegStiff").Length > 0 ? D(x, "LimNegStiff") : null;
                bool? use = divide && S(x, "UseHngLenOW").Length > 0 ? Yes(x, "UseHngLenOW") : null;
                hingeAssigns.Add(($"frame {f}: hinge overwrites", e => e.SetHingeOverwrites(f, divide, length, use, noDrop, ratio)));
            }
        }
        Each("FRAME OFFSET ALONG LENGTH ASSIGNMENTS", "Frame", r =>
        {
            var f = S(r, "Frame"); var (i, j, k) = (S(r, "LengthI").Length > 0 ? D(r, "LengthI") : 0, S(r, "LengthJ").Length > 0 ? D(r, "LengthJ") : 0, r.ContainsKey("RigidFactor") ? D(r, "RigidFactor") : 0);
            if (S(r, "Type") is { Length: > 0 } t && t.ToUpperInvariant() is not ("USER" or "AUTOMATIC")) return Row(r);
            var auto = S(r, "Type").Equals("Automatic", StringComparison.OrdinalIgnoreCase);
            Do($"frame {f}: end offsets {(auto ? "automatic from connectivity" : $"{N(i)} {N(j)}")} {N(k)}", e => e.SetFrameEndOffsets(f, i, j, k, auto)); return null;
        });
        Each("AREA STIFFNESS MODIFIERS", "Area", r =>
        {
            var a = S(r, "Area"); var v = Values(r, "f11", "f22", "f12", "m11", "m22", "m12", "v13", "v23", "MassMod", "WeightMod");
            Do($"area {a}: modifiers {string.Join(" ", v.Select(N))}", e => e.SetAreaModifiers(a, v)); return null;
        });
        AreaAssignSteps(was, now, owned, Do, Handled);
        Each("AREA LOCAL AXES ASSIGNMENTS 1 - TYPICAL", "Area", r =>
        {
            var a = S(r, "Area"); var angle = D(r, "Angle");
            Do($"area {a}: local axis angle {N(angle)}", e => e.SetAreaLocalAngle(a, angle)); return null;
        });
        // Advanced local axes of frames and areas (SdbEdits.LocalAxes; Ahmed 2026-12-23), after their angles; a link's go with its other changes.
        foreach (var kind in new[] { "Frame", "Area" })
        {
            var (t1, t2) = ($"{kind.ToUpperInvariant()} LOCAL AXES ASSIGNMENTS 1 - TYPICAL", $"{kind.ToUpperInvariant()} LOCAL AXES ASSIGNMENTS 2 - ADVANCED");
            var (before, after, angles) = (ByKey(was, t2, kind), ByKey(now, t2, kind), ByKey(now, t1, kind));
            foreach (var name in before.Keys.Union(after.Keys))
            {
                var (a, b) = (before.GetValueOrDefault(name), after.GetValueOrDefault(name));
                foreach (var r in new[] { a, b }) if (r is not null) Handled(t2, r);
                if (a is not null && b is not null && Row(a) == Row(b) || b is null && owned.Contains((kind, name))) continue;
                var angle = angles.TryGetValue(name, out var turned) ? D(turned, "Angle") : 0;
                Do($"{kind.ToLowerInvariant()} {name}: {(b is null ? "local axes no longer advanced" : "advanced local axes")}", e => e.SetLocalAxes(kind, name, angle, b));
            }
        }
        {
            // A solid's three angles and its advanced axes are one record (SR01, SR02, 2027-01-02).
            const string t1 = SdbEdits.SolidAxesTable, t2 = SdbEdits.SolidAxes2Table;
            var (a1, a2, b1, b2) = (ByKey(was, t1, "Solid"), ByKey(was, t2, "Solid"), ByKey(now, t1, "Solid"), ByKey(now, t2, "Solid"));
            foreach (var name in a1.Keys.Concat(a2.Keys).Concat(b1.Keys).Concat(b2.Keys).Distinct(StringComparer.Ordinal).ToList())
            {
                var (had1, had2, has1, has2) = (a1.GetValueOrDefault(name), a2.GetValueOrDefault(name), b1.GetValueOrDefault(name), b2.GetValueOrDefault(name));
                foreach (var (table, r) in new[] { (t1, had1), (t2, had2), (t1, has1), (t2, has2) }) if (r is not null) Handled(table, r);
                static string Said(Dictionary<string, string>? r) => r is null ? "" : Row(r);
                if (Said(had1) == Said(has1) && Said(had2) == Said(has2) || has1 is null && has2 is null && owned.Contains(("Solid", name))) continue;
                double[] angles = has1 is null ? [0, 0, 0] : [.. SolidAngles.Select(k => D(has1, k))];
                Do($"solid {name}: local axes {string.Join(" ", angles.Select(N))}{(has2 is null ? "" : ", advanced")}", e => e.SetSolidAxes(name, angles, has2));
            }
        }
        JointAssignSteps(was, now, Do, No, Handled);
        ConstraintSteps(was, now, owned, Do, Delete, No, Handled);
        // A joint may be in several constraints: one row per joint and constraint, so rows are matched whole.
        {
            var (gone, added) = Diff(T(was, "JOINT CONSTRAINT ASSIGNMENTS"), T(now, "JOINT CONSTRAINT ASSIGNMENTS"));
            foreach (var r in T(was, "JOINT CONSTRAINT ASSIGNMENTS").Concat(T(now, "JOINT CONSTRAINT ASSIGNMENTS"))) Handled("JOINT CONSTRAINT ASSIGNMENTS", r);
            foreach (var r in added)
            {
                var j = S(r, "Joint"); var c = S(r, "Constraint");
                Do($"joint {j}: constraint {c}", e => e.AddToConstraint(j, c));
            }
            foreach (var r in gone)
            {
                var j = S(r, "Joint"); var c = S(r, "Constraint");
                if (owned.Contains(("Joint", j)) || owned.Contains(("Constraint", c))) continue; // a deleted joint or constraint takes its entries
                Do($"joint {j}: out of constraint {c}", e => e.RemoveFromConstraint(j, c));
            }
            // SAP2000 lists a new diaphragm in every auto wind of the model by itself (X12c, 2026-12-22): done here too, and what it
            // works out for it is not the Engine's to give.
            if (NewDiaphragms(was, now) is { Count: > 0 } made && T(was, "LOAD PATTERN DEFINITIONS").Any(r => S(r, "DesignType") == "Wind" && S(r, "AutoLoad") is not ("" or "None")))
            {
                foreach (var r in T(now, SdbWind.ExposureTable).Where(r => made.Contains(S(r, "Diaphragm")))) Handled(SdbWind.ExposureTable, r);
                Do($"auto winds: diaphragm {string.Join(", ", made)}", e => e.WindsTakeDiaphragms());
            }
        }

        // Joint patterns (Define > Joint Patterns), as PatternDef.SetPattern adds one (sap-writer x033: JP2 after Default;
        // SdbEdits.AddJointPattern), and one deleted (X8g, 2026-12-22); before the loads, which may name one (C1h).
        {
            const string jp = "JOINT PATTERN DEFINITIONS";
            var a = ByKey(was, jp, "Pattern");
            var b = ByKey(now, jp, "Pattern");
            foreach (var (name, r) in b)
            {
                Handled(jp, r);
                if (a.TryGetValue(name, out var old)) { Handled(jp, old); if (Row(old) != Row(r)) No($"a change to joint pattern {name}"); continue; }
                if (r.Keys.Any(k => !k.Equals("Pattern", StringComparison.OrdinalIgnoreCase) && !k.Equals("GUID", StringComparison.OrdinalIgnoreCase) && S(r, k).Length > 0)) { No($"joint pattern {name} ({Row(r)})"); continue; }
                owned.Add(("Pattern", name));
                Do($"add joint pattern {name}", e => e.AddJointPattern(name));
            }
            foreach (var (name, old) in a.Where(kv => !b.ContainsKey(kv.Key)))
            {
                Handled(jp, old);
                if (now.Any(t => t.Key != jp && (t.Key.StartsWith("JOINT PATTERN", StringComparison.OrdinalIgnoreCase) && t.Value.Any(r => S(r, "Pattern") == name) || t.Value.Any(r => S(r, "JointPat") == name || S(r, "JtPattern") == name)))) No($"deleting joint pattern {name}, which the model's assignments use");
                else Delete($"delete joint pattern {name}", e => e.DeleteJointPattern(name));
            }
        }

        PatternValueSteps(was, now, Do, Handled); // before a joint pattern goes, after a new one is there

        // New loads on joints and frames (point and temperature), in any pattern.
        foreach (var table in new[] { "JOINT LOADS - FORCE", "FRAME LOADS - POINT", "FRAME LOADS - TEMPERATURE", "JOINT LOADS - GROUND DISPLACEMENT", "FRAME LOADS - GRAVITY", "FRAME LOADS - STRAIN", "FRAME LOADS - DEFORMATION", "FRAME LOADS - TARGET FORCE" })
        {
            var (gone, added) = Diff(T(was, table), T(now, table));
            // A joint force of the file changed or taken away (a code's story forces given again, set_lateral_load on Model-B,
            // every-command test 2026-12-06): paired by joint and pattern, in the global system, changed in its own record.
            if (table == "JOINT LOADS - FORCE")
            {
                static bool Global(Dictionary<string, string> r) => S(r, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase);
                string K(Dictionary<string, string> r) => S(r, "Joint") + "|" + S(r, "LoadPat");
                var waiting = added.Where(Global).GroupBy(K).ToDictionary(g => g.Key, g => new Queue<Dictionary<string, string>>(g));
                foreach (var r in gone.ToList())
                {
                    if (!Global(r) || owned.Contains(("Joint", S(r, "Joint")))) continue;
                    var j = S(r, "Joint"); var pattern = S(r, "LoadPat"); var old = Values(r, "F1", "F2", "F3", "M1", "M2", "M3");
                    Handled(table, r); gone.Remove(r);
                    if (waiting.TryGetValue(K(r), out var q) && q.Count > 0)
                    {
                        var n = q.Dequeue(); Handled(table, n); added.Remove(n);
                        var v = Values(n, "F1", "F2", "F3", "M1", "M2", "M3");
                        Do($"joint {j}: force in {pattern} {string.Join(" ", old.Select(N))} -> {string.Join(" ", v.Select(N))}", e => e.ChangeJointForce(j, pattern, old, v));
                    }
                    else Do($"joint {j}: delete force {string.Join(" ", old.Select(N))} in {pattern}", e => e.DeleteJointForce(j, pattern, old));
                }
            }
            // A frame temperature load taken away (P16b: FrameObj.DeleteLoadTemperature, frame 213 in DEAD), when no other
            // temperature load of that frame and pattern comes in its place.
            if (table == "FRAME LOADS - TEMPERATURE")
                foreach (var r in gone.ToList())
                {
                    var (tf, tp) = (S(r, "Frame"), S(r, "LoadPat"));
                    if (owned.Contains(("Frame", tf))) continue;
                    var (typeGone, valueGone) = Temperature(r);
                    Handled(table, r); gone.Remove(r);
                    // One with another in its place is taken off before that is added.
                    var step = $"frame {tf}: delete {(typeGone == "Temperature" ? "temperature" : typeGone)} {N(valueGone)} in {tp}";
                    if (added.Any(n => S(n, "Frame") == tf && S(n, "LoadPat") == tp)) Do(step, e => e.DeleteFrameTemperature(tf, tp, typeGone, valueGone));
                    else Delete(step, e => e.DeleteFrameTemperature(tf, tp, typeGone, valueGone));
                }
            foreach (var r in gone) { Handled(table, r); if (!owned.Contains(("Frame", S(r, "Frame"))) && !owned.Contains(("Joint", S(r, "Joint")))) TakeOff(table, r); }
            void TakeOff(string table, Dictionary<string, string> r)
            {
                var on = S(r, S(r, "Frame").Length > 0 ? "Frame" : "Joint");
                string[] fields = table switch { "FRAME LOADS - POINT" => ["RelDist", S(r, "Moment").Length > 0 ? "Moment" : "Force"], "FRAME LOADS - GRAVITY" => ["MultiplierX", "MultiplierY", "MultiplierZ"],
                    "FRAME LOADS - STRAIN" => [Curved(r) ? "Curvature" : "Strain"], "FRAME LOADS - TARGET FORCE" => [.. SdbEdits.TargetForceNames.Where(k => S(r, k).Length > 0)], "FRAME LOADS - DEFORMATION" => [.. SdbEdits.DeformationNames.Where(k => S(r, k).Length > 0)],
                    "JOINT LOADS - FORCE" => ["F1", "F2", "F3", "M1", "M2", "M3"], _ => ["U1", "U2", "U3", "R1", "R2", "R3"] };
                long? way = Directions.TryGetValue(S(r, "Dir"), out var w) ? w : table == "FRAME LOADS - STRAIN" ? Array.IndexOf(SdbEdits.StrainComponents, S(r, "Component")) + 1 : null;
                Do($"{on}: take off a load in {S(r, "LoadPat")} ({table})", e => e.DeleteLoad(table, on, S(r, "LoadPat"), way, Values(r, fields)));
            }
            foreach (var r in added)
            {
                Handled(table, r);
                var pattern = S(r, "LoadPat");
                switch (table)
                {
                    case "JOINT LOADS - FORCE":
                        var j = S(r, "Joint"); var v = Values(r, "F1", "F2", "F3", "M1", "M2", "M3");
                        Do($"joint {j}: force {string.Join(" ", v.Select(N))} in {pattern}", e => e.AddJointForce(j, pattern, v, S(r, "CoordSys")));
                        break;
                    case "FRAME LOADS - POINT":
                        // A point force or moment along a global direction (a point moment: assign_sap_loads on P01 and Model-B,
                        // 0.4.113 SAP2000 report bug 3, Ehab 2026-12-07; SdbEdits.AddFramePointForce says where it comes from).
                        if (S(r, "Type") is not ("Force" or "Moment") || S(r, "DistType") != "RelDist" || !Directions.TryGetValue(S(r, "Dir"), out var dir) || (dir <= 3) != (S(r, "CoordSys") == "Local")) { No($"frame point load {Row(r)} (Assign > Frame Loads > Point: a force or moment at a relative distance)"); break; }
                        var f = S(r, "Frame"); var isMoment = S(r, "Type") == "Moment"; var (at, force) = (D(r, "RelDist"), D(r, isMoment && S(r, "Moment").Length > 0 ? "Moment" : "Force"));
                        Do($"frame {f}: point {(isMoment ? "moment" : "force")} {N(force)} at {N(at)} in {pattern}", e => e.AddFramePointForce(f, pattern, at, force, dir, isMoment, S(r, "CoordSys")));
                        break;
                    case "JOINT LOADS - GROUND DISPLACEMENT":
                        // P1 (pc-captures/tonight, 2026-12-14): PointObj.SetLoadDispl in GLOBAL (SdbEdits.AddJointGroundDisplacement).
                        var gj = S(r, "Joint"); var gv = Values(r, "U1", "U2", "U3", "R1", "R2", "R3");
                        Do($"joint {gj}: ground displacement {string.Join(" ", gv.Select(N))} in {pattern}", e => e.AddJointGroundDisplacement(gj, pattern, gv, S(r, "CoordSys")));
                        break;
                    case "FRAME LOADS - GRAVITY":
                        // P1: FrameObj.SetLoadGravity in GLOBAL (SdbEdits.AddFrameGravity).
                        var gf = S(r, "Frame"); var (mx, my, mz) = (D(r, "MultiplierX"), D(r, "MultiplierY"), D(r, "MultiplierZ"));
                        Do($"frame {gf}: gravity {N(mx)} {N(my)} {N(mz)} in {pattern}", e => e.AddFrameGravity(gf, pattern, mx, my, mz, S(r, "CoordSys")));
                        break;
                    case "FRAME LOADS - STRAIN":
                        var sf = S(r, "Frame"); var (part, strain) = (S(r, "Component"), D(r, Curved(r) ? "Curvature" : "Strain")); var sby = S(r, "JtPattern");
                        if (!SdbEdits.StrainComponents.Contains(part, StringComparer.OrdinalIgnoreCase)) { No($"frame strain load {Row(r)}"); break; }
                        Do($"frame {sf}: {part} {N(strain)} in {pattern}{(sby is "" or "None" ? "" : $" by {sby}")}", e => e.AddFrameStrain(sf, pattern, part, strain, sby));
                        break;
                    case "FRAME LOADS - DEFORMATION" or "FRAME LOADS - TARGET FORCE":
                        var (df, forces) = (S(r, "Frame"), table == "FRAME LOADS - TARGET FORCE");
                        var six = forces ? SdbEdits.TargetForceNames : SdbEdits.DeformationNames;
                        double?[] parts = [.. six.Select(k => S(r, k).Length > 0 ? D(r, k) : (double?)null)];
                        double[]? where = forces ? [.. six.Select(k => S(r, "RelLoc" + k).Length > 0 ? D(r, "RelLoc" + k) : 0.5)] : null;
                        Do($"frame {df}: {(forces ? "target force" : "deformation")} {string.Join(" ", six.Where((_, i) => parts[i] is not null).Select(k => $"{k} {S(r, k)}"))} in {pattern}", e => e.AddFrameDeformation(df, pattern, parts, where));
                        break;
                    default:
                        var ft = S(r, "Frame"); var (heat, t) = Temperature(r); var jp = S(r, "JtPattern");
                        if (!SdbEdits.TemperatureTypes.Contains(heat, StringComparer.OrdinalIgnoreCase)) { No($"frame temperature load {Row(r)}"); break; }
                        Do($"frame {ft}: {(heat == "Temperature" ? "temperature" : heat)} {N(t)} in {pattern}{(jp is "" or "None" ? "" : $" by {jp}")}", e => e.AddFrameTemperature(ft, pattern, t, heat, jp));
                        break;
                }
            }
        }

        TendonForceSteps(was, now, owned, Do, No, Handled);

        // An area's edge releases, all of them together (Q3b, 2026-12-23).
        {
            const string table = "AREA EDGE RELEASE ASSIGNMENTS";
            var (gone, added) = Diff(T(was, table), T(now, table));
            foreach (var r in gone.Concat(added)) Handled(table, r);
            foreach (var area in gone.Concat(added).Select(r => S(r, "Area")).Distinct(StringComparer.Ordinal))
            {
                var rows = T(now, table).Where(r => S(r, "Area") == area).ToList();
                if (rows.Count == 0 && owned.Contains(("Area", area))) continue;
                Do($"area {area}: {(rows.Count == 0 ? "no edge releases" : string.Join(", ", rows.Select(r => $"edge {S(r, "Edge")} released {S(r, "ReleasedDOF")}")))}",
                    e => e.SetEdgeReleases(area, [.. rows.Select(r => ((int)D(r, "Edge"), S(r, "ReleasedDOF"), D(r, S(r, "StiffRot").Length > 0 ? "StiffRot" : "StiffTrans")))]));
            }
        }
        // Rebar sizes, user functions and mass sources the Engine added (button test, Ahmed 2026-12-05: no refusals).
        Dictionary<string, List<Dictionary<string, string>>> Groups(Dictionary<string, List<Dictionary<string, string>>> t, string table, string key) =>
            (t.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, key), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var wasRebar = Groups(was, "REBAR SIZES", "RebarID");
        foreach (var (name, rows) in Groups(now, "REBAR SIZES", "RebarID"))
        {
            if (wasRebar.ContainsKey(name)) continue;
            var r = rows[0]; rows.ForEach(x => Handled("REBAR SIZES", x));
            Do($"add rebar size {name}", e => e.AddRebarSize(name, D(r, "Area"), D(r, "Diameter")));
        }
        // A deleted rebar size (P15g CPM17, X8c; SdbEdits.DeleteRebarSize).
        var nowRebar = Groups(now, "REBAR SIZES", "RebarID");
        foreach (var (name, rows) in wasRebar.Where(kv => !nowRebar.ContainsKey(kv.Key)))
        {
            rows.ForEach(x => Handled("REBAR SIZES", x));
            Delete($"delete rebar size {name}", e => e.DeleteRebarSize(name));
        }
        foreach (var (table, type, xKey, yKey) in new[] { ("FUNCTION - RESPONSE SPECTRUM - USER", "RS", "Period", "Accel"), ("FUNCTION - TIME HISTORY - USER", "TH", "Time", "Value"),
            ("FUNCTION - POWER SPECTRAL DENSITY - USER", "PSD", "Frequency", "Value"), ("FUNCTION - STEADY STATE - USER", "SS", "Frequency", "Value") })
        {
            var wasFunctions = Groups(was, table, "Name");
            foreach (var (name, rows) in Groups(now, table, "Name"))
            {
                // One the file has in another table, a code's spectrum made a user function, is changed in its place below.
                if (wasFunctions.ContainsKey(name) || was.Any(kv => kv.Key.StartsWith("FUNCTION - ", StringComparison.OrdinalIgnoreCase) && kv.Value.Exists(r => S(r, "Name") == name))) continue;
                rows.ForEach(x => Handled(table, x));
                var xs = rows.Select(x => D(x, xKey)).ToArray(); var ys = rows.Select(x => D(x, yKey)).ToArray();
                double? damping = type == "RS" && rows[0].ContainsKey("FuncDamp") ? D(rows[0], "FuncDamp") : null;
                Do($"add {type} function {name}", e => e.AddFunction(name, type, xs, ys, damping));
            }
        }
        // A code's spectrum or a generated history (Q1t to Q1x and Q2, 2026-12-23), new or in the place of the file's function
        // of that name, and a user function with new points.
        {
            static (string X, string Y) Axes(int type) => type switch { 1 => ("Period", "Accel"), 2 => ("Time", "Value"), _ => ("Frequency", "Value") };
            var wasOf = was.Where(kv => kv.Key.StartsWith("FUNCTION - ", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("FUNCTION - PLOT FUNCTIONS", StringComparison.OrdinalIgnoreCase))
                .SelectMany(kv => kv.Value.GroupBy(r => S(r, "Name")).Select(g => (Table: kv.Key, Name: g.Key, Rows: g.ToList()))).GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            // The matched histories last: they name a spectrum and a history, which may be new too.
            foreach (var (table, all) in now.Where(kv => kv.Key.StartsWith("FUNCTION - ", StringComparison.OrdinalIgnoreCase)).OrderBy(kv => kv.Key.Contains(" - MATCHED", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var shape = SapFunctionRecords.Of(table);
                var matched = table.Equals(SdbEdits.MatchedTable, StringComparison.OrdinalIgnoreCase);
                var type = shape?.Type ?? table.ToUpperInvariant() switch
                {
                    "FUNCTION - RESPONSE SPECTRUM - USER" => 1, "FUNCTION - TIME HISTORY - USER" => 2, "FUNCTION - POWER SPECTRAL DENSITY - USER" => 3, "FUNCTION - STEADY STATE - USER" => 4, SdbEdits.MatchedTable => 2, _ => 0,
                };
                if (type == 0) continue;
                foreach (var g in all.GroupBy(r => S(r, "Name")).ToList())
                {
                    var (name, rows) = (g.Key, g.ToList());
                    var had = wasOf.TryGetValue(name, out var old);
                    if (shape is null && !had && !matched) continue; // a new user function, above
                    if (had && old.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && old.Rows.Count == rows.Count && old.Rows.Zip(rows).All(p => Row(p.First) == Row(p.Second))) continue;
                    rows.ForEach(x => Handled(table, x));
                    if (had) old.Rows.ForEach(x => Handled(old.Table, x));
                    var (xKey, yKey) = Axes(type);
                    if (shape is null or { HasPoints: true } && rows.Exists(x => S(x, xKey).Length == 0)) { No($"function {name} without its points"); continue; }
                    var curve = shape is null or { HasPoints: true };
                    double[] xs = curve ? [.. rows.Select(x => D(x, xKey))] : [], ys = curve ? [.. rows.Select(x => D(x, yKey))] : [];
                    double? damping = type == 1 && S(rows[0], "FuncDamp").Length > 0 ? D(rows[0], "FuncDamp") : null;
                    var words = matched ? "matched" : shape is null ? "user" : table[(table.LastIndexOf(" - ", StringComparison.Ordinal) + 3)..];
                    Do($"{(had ? "change" : "add")} {words} function {name}", e =>
                    {
                        if (matched) e.SetMatchedHistory(name, rows[0].ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase), xs, ys, had);
                        else if (shape is not null) e.SetCodedFunction(name, shape, rows[0], xs, ys, damping, had);
                        else e.ChangeFunction(name, type, xs, ys, damping);
                    });
                }
            }
        }
        // A deleted function of any kind goes with its points (P15g CPM-PSDU; SdbEdits.DeleteFunction: the last one only).
        {
            static bool IsFunction(string t) => t.StartsWith("FUNCTION - ", StringComparison.OrdinalIgnoreCase);
            var kept = now.Where(kv => IsFunction(kv.Key)).SelectMany(kv => kv.Value).Select(r => S(r, "Name")).ToHashSet(StringComparer.Ordinal);
            var gone = new HashSet<string>(StringComparer.Ordinal);
            var used = now.Where(kv => kv.Key.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value).Select(r => S(r, "Function")).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
            bool UsedByCase(string n) => used.Contains(n);
            foreach (var (table, rows) in was.Where(kv => IsFunction(kv.Key)))
                foreach (var r in rows.Where(r => !kept.Contains(S(r, "Name"))))
                {
                    Handled(table, r);
                    if (gone.Add(S(r, "Name"))) { var name = S(r, "Name"); Delete($"delete function {name}", e => e.DeleteFunction(name, UsedByCase)); }
                }
        }
        var wasMass = Groups(was, "MASS SOURCE", "MassSource");
        var nowMass = Groups(now, "MASS SOURCE", "MassSource");
        foreach (var (name, rows) in nowMass)
        {
            if (wasMass.TryGetValue(name, out var had))
            {
                // The file's own mass source, no longer the default once the Engine adds a new default: SAP2000 does that.
                if (had.Count == rows.Count && had.Zip(rows).All(p => Row(p.First.Where(kv => kv.Key != "IsDefault").ToDictionary()) == Row(p.Second.Where(kv => kv.Key != "IsDefault").ToDictionary())))
                    { had.ForEach(x => Handled("MASS SOURCE", x)); rows.ForEach(x => Handled("MASS SOURCE", x)); continue; }
                // A mass source the file has, changed (its elements, added mass or load patterns): changed in place as
                // SourceMass.SetMassSource does with a name the model has, proven byte for byte against SAP2000's own save
                // (sap-writer-z z007). Before, the change was left unwritten and the save refused: define_mass_source on P01
                // and Model-B, 8 checks of the 0.4.115 every-command test.
                had.ForEach(x => Handled("MASS SOURCE", x)); rows.ForEach(x => Handled("MASS SOURCE", x));
                var cr = rows[0];
                var changedLoads = rows.Where(x => S(x, "LoadPat").Length > 0).Select(x => (S(x, "LoadPat"), D(x, "Multiplier"))).ToList();
                Do($"change mass source {name}", e => e.SetMassSource(name, Yes(cr, "Elements"), Yes(cr, "Masses"), changedLoads, Yes(cr, "IsDefault"), Yes(cr, "Loads")));
                continue;
            }
            rows.ForEach(x => Handled("MASS SOURCE", x));
            var r = rows[0];
            var loads = rows.Where(x => S(x, "LoadPat").Length > 0).Select(x => (S(x, "LoadPat"), D(x, "Multiplier"))).ToList();
            Do($"add mass source {name}", e => e.AddMassSource(name, Yes(r, "Elements"), Yes(r, "Masses"), loads, Yes(r, "IsDefault"), Yes(r, "Loads")));
        }
        // A mass source the Engine does not hold stays in the file as it is: the Engine keeps one at a time.
        foreach (var (name, rows) in wasMass) if (!nowMass.ContainsKey(name)) rows.ForEach(x => Handled("MASS SOURCE", x));

        // Groups: new groups and new members.
        long Color(string word) => SdbModel.Colors.FirstOrDefault(kv => kv.Value.Equals(word, StringComparison.OrdinalIgnoreCase)) is { Value: not null } kv ? kv.Key
            : EdbEdits.ColourNumber(word) ?? throw new InvalidDataException($"the colour {word}");
        var wasGroups = ByKey(was, "GROUPS 1 - DEFINITIONS", "GroupName");
        foreach (var (name, r) in ByKey(now, "GROUPS 1 - DEFINITIONS", "GroupName"))
        {
            Handled("GROUPS 1 - DEFINITIONS", r);
            if (wasGroups.TryGetValue(name, out var old)) { Handled("GROUPS 1 - DEFINITIONS", old); if (Row(old) != Row(r)) Change("GROUPS 1 - DEFINITIONS", old, r, $"group {name}"); continue; }
            var on = r.Where(kv => kv.Value == "Yes").Select(kv => kv.Key).ToList();
            var colour = S(r, "Color");
            owned.Add(("GroupName", name));
            Do($"add group {name}", e => e.AddGroup(name, Color(colour), on));
        }
        // A deleted group takes its object lists with it; the objects stay (sap-cmd4 F04: SdbEdits.DeleteGroup).
        foreach (var r in wasGroups.Values)
        {
            var name = S(r, "GroupName");
            if (ByKey(now, "GROUPS 1 - DEFINITIONS", "GroupName").ContainsKey(name)) continue;
            Handled("GROUPS 1 - DEFINITIONS", r);
            owned.Add(("GroupName", name));
            Delete($"delete group {name}", e => e.DeleteGroup(name));
        }
        {
            var (gone, added) = Diff(T(was, "GROUPS 2 - ASSIGNMENTS"), T(now, "GROUPS 2 - ASSIGNMENTS"));
            foreach (var r in gone)
            {
                Handled("GROUPS 2 - ASSIGNMENTS", r);
                // By its own kind: joint 14 stayed in its group because a frame 14 was new (2027-01-02).
                if (owned.Contains(("GroupName", S(r, "GroupName"))) || owned.Contains((S(r, "ObjectType"), S(r, "ObjectLabel"))) || S(r, "ObjectType") is "Cable" or "Tendon" && owned.Contains(("Frame", S(r, "ObjectLabel")))) continue;
                // An object taken out of a group that stays (P15g: frame 214 out of CPM-SCG; SdbEdits.RemoveFromGroup).
                var (group, type, label) = (S(r, "GroupName"), S(r, "ObjectType"), S(r, "ObjectLabel"));
                if (type is "Joint" or "Frame" or "Area" or "Cable" or "Tendon" or "Solid" or "Link" && wasGroups.ContainsKey(group) && ByKey(now, "GROUPS 1 - DEFINITIONS", "GroupName").ContainsKey(group))
                    Do($"take {type} {label} out of group {group}", e => e.RemoveFromGroup(group, type, label));
                else No($"taking {type} {label} out of group {group}");
            }
            foreach (var r in added)
            {
                Handled("GROUPS 2 - ASSIGNMENTS", r);
                var (g, kind, obj) = (S(r, "GroupName"), S(r, "ObjectType"), S(r, "ObjectLabel"));
                // A new object goes into group ALL with it (the writer's add does that).
                if (g == "ALL" && (owned.Contains((kind, obj)) || owned.Contains(("Frame", obj)) || owned.Contains(("Area", obj)) || owned.Contains(("Joint", obj)))) continue;
                // a new link is made after the groups (below), and goes into them then
                if (kind == "Link" && !ByKey(was, "CONNECTIVITY - LINK", "Link").ContainsKey(obj)) continue;
                Do($"{kind.ToLowerInvariant()} {obj} into group {g}", e => e.AddToGroup(g, kind, obj));
            }
        }

        // Section cuts by a group, analysis results at the default location (x062), as Define > Section Cuts adds them, after
        // the groups (a cut may be by a group the Engine added).
        var wasCuts = ByKey(was, "SECTION CUTS 1 - GENERAL", "CutName");
        var nowCuts = ByKey(now, "SECTION CUTS 1 - GENERAL", "CutName");
        // A cut's quadrilateral corners, four rows a quadrilateral, as SAP2000 26.3 exports them (P15f CPM-SC13).
        static List<Dictionary<string, string>> CutCorners(Dictionary<string, List<Dictionary<string, string>>> t, string cut) => t.GetValueOrDefault("SECTION CUTS 3 - QUADRILATERAL DEFINITIONS")?.Where(q => S(q, "SectionCut") == cut).ToList() ?? [];
        const string CutAxesTable = "SECTION CUTS 2 - ADVANCED LOCAL AXES";
        static Dictionary<string, string>? Advanced(Dictionary<string, List<Dictionary<string, string>>> t, string cut) => t.GetValueOrDefault(CutAxesTable)?.FirstOrDefault(q => S(q, "SectionCut") == cut);
        static string CornerText(List<Dictionary<string, string>> rows) => string.Join(";", rows.Select(q => $"{Value(S(q, "X"))},{Value(S(q, "Y"))},{Value(S(q, "Z"))}"));
        foreach (var (name, r) in nowCuts)
        {
            Handled("SECTION CUTS 1 - GENERAL", r);
            var corners = CutCorners(now, name);
            foreach (var q in corners) Handled("SECTION CUTS 3 - QUADRILATERAL DEFINITIONS", q);
            var advancedRow = Advanced(now, name);
            if (advancedRow is not null) Handled(CutAxesTable, advancedRow);
            var again = false;
            if (wasCuts.TryGetValue(name, out var old))
            {
                Handled("SECTION CUTS 1 - GENERAL", old);
                var oldCorners = CutCorners(was, name);
                foreach (var q in oldCorners) Handled("SECTION CUTS 3 - QUADRILATERAL DEFINITIONS", q);
                var oldAdvanced = Advanced(was, name);
                if (oldAdvanced is not null) Handled(CutAxesTable, oldAdvanced);
                if (Row(old) == Row(r) && CornerText(oldCorners) == CornerText(corners) && (oldAdvanced is null ? advancedRow is null : advancedRow is not null && Row(oldAdvanced) == Row(advancedRow))) continue;
                // A changed cut: the old one goes and the new one takes its name (P15g and P15f), at the end of the list.
                again = true;
            }
            bool Zero(string k) => !r.ContainsKey(k) || Value(S(r, k)) == "0";
            double Num(string k) => S(r, k).Length == 0 ? 0 : D(r, k);
            var design = S(r, "ResultType").Equals("Design", StringComparison.OrdinalIgnoreCase);
            var type = !design ? 1 : S(r, "DesignType").ToUpperInvariant() switch { "WALL" => 2, "SPANDREL" => 3, "SLAB" => 4, _ => 0 };
            // What P15f showed (2026-12-15): by a group, analysis or wall/spandrel/slab design, at the default place or a
            // user one, turned about one axis; a design cut's element side Positive. Quadrilateral cuts, advanced axes and
            // the Engine's other element sides were not in the save.
            // Quadrilaterals, analysis results at the default place, not turned: as P15f saved CPM-SC13 and S11 its two-
            // quadrilateral SC-2Q (2026-12-22). Advanced local axes: SAP2000's defaults on an analysis cut by a group (S11 SC-ADV).
            var advanced = Yes(r, "AdvanceAxes") || advancedRow is not null;
            var quad = S(r, "DefinedBy").StartsWith("Quad", StringComparison.OrdinalIgnoreCase);
            if (!quad && !S(r, "DefinedBy").Equals("Group", StringComparison.OrdinalIgnoreCase) || type == 0 || quad && (corners.Count == 0 || corners.Count % 4 != 0)
                || !quad && !design && S(r, "ElemSide") == "Negative" || !design && r.ContainsKey("DesignAngle") && !Zero("DesignAngle"))
            { No($"section cut {name} ({Row(r)}: a cut is by a group or by quadrilaterals of four corners; only a design one or one by quadrilaterals has a side)"); continue; }
            var cut = new SdbEdits.SdbCut(name, S(r, "Group"), type, design ? Num("DesignAngle") : 0, !r.ContainsKey("DefaultLoc") || Yes(r, "DefaultLoc"),
                Num("GlobalX"), Num("GlobalY"), Num("GlobalZ"), design ? 0 : Num("AngleA"), design ? 0 : Num("AngleB"), design ? 0 : Num("AngleC"), Advanced: advanced, Negative: (design || quad) && S(r, "ElemSide") == "Negative",
                Quad: quad ? corners.Select(q => new[] { D(q, "X"), D(q, "Y"), D(q, "Z") }).ToList() : null);
            if (cut.DefaultLoc && (cut.X != 0 || cut.Y != 0 || cut.Z != 0)) cut = cut with { X = 0, Y = 0, Z = 0 };
            Do($"add section cut {name} by {(quad ? corners.Count == 4 ? "a quadrilateral" : $"{corners.Count / 4} quadrilaterals" : $"group {cut.Group}")}", e => { if (again) e.DeleteSectionCut(name); e.AddSectionCut(advancedRow is null ? cut : cut with { Axes = e.OwnAxes(advancedRow) }); });
        }
        foreach (var (name, r) in wasCuts) if (!nowCuts.ContainsKey(name)) { Handled("SECTION CUTS 1 - GENERAL", r); foreach (var q in CutCorners(was, name)) Handled("SECTION CUTS 3 - QUADRILATERAL DEFINITIONS", q); if (Advanced(was, name) is { } ar) Handled(CutAxesTable, ar); Delete($"delete section cut {name}", e => e.DeleteSectionCut(name)); }
        // A Cover Plated I's record from its rows, or null with the reason said.
        const string CoverTable = "FRAME SECTION PROPERTIES 07 - BUILT UP I";
        Action<SdbEdits, string>? CoverPlated(string name, Dictionary<string, string> r)
        {
            var rows = T(now, CoverTable).Where(x => S(x, "SectionName") == name).ToList();
            foreach (var x in rows) Handled(CoverTable, x);
            var own = rows.FirstOrDefault(x => S(x, "ItemType") == "I Section");
            if (own is null || S(own, "ISection").Length == 0) { No($"Cover Plated I {name} (no I section in its 'Frame Section Properties 07 - Built Up I' rows)"); return null; }
            SdbEdits.CoverPlate? Plate(string word) => rows.FirstOrDefault(x => S(x, "ItemType") == word) is { } p ? new(D(p, "Width"), D(p, "Thick"), S(p, "Material")) : null;
            var fields = ShapedFields(10, r);
            if (fields is null) { No($"Cover Plated I {name} (its properties are not in its row)"); return null; }
            // The principal values SAP2000 keeps beside them (fields 48 to 53).
            (fields["48"], fields["49"], fields["50"], fields["51"]) = (fields["I33"], fields["I22"], fields["R33"], fields["R22"]);
            (fields["52"], fields["53"]) = (Math.Min(fields["S33Top"], fields["S33Bot"]), Math.Min(fields["S22Left"], fields["S22Right"]));
            var colour = S(r, "Color");
            // An unticked Overwrite Fy is left out of the row and 0 in the record.
            double Fy(string k) => S(own, k).Length > 0 ? D(own, k) : 0;
            return (e, to) => e.AddCoverPlatedSection(to, S(own, "ISection"), (Fy("FyTF"), Fy("FyW"), Fy("FyBF")), Plate("Top Cover Plate"), Plate("Bottom Cover Plate"), fields, colour.Length > 0 ? Color(colour) : null);
        }
        // A steel joist's record from its rows, or null with the reason said.
        const string JoistGeneral = "FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL", JoistData = "FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA";
        (string What, Action<SdbEdits, string> Add)? Joist(string name)
        {
            var g = T(now, JoistGeneral).FirstOrDefault(x => S(x, "SectionName") == name);
            if (g is null) { No($"steel joist {name} (no 'Frame Section Properties 10 - Steel Joist General' row)"); return null; }
            // SAP2000 has two types, Standard and Envelope, and reads any other word as Envelope (DJ: User, Composite, Truss, K, LH,
            // KCS and a made-up word, all seven saved as type 2, 2026-12-23).
            var type = S(g, "JoistType");
            var other = type is not ("" or "Standard" or "Envelope");
            if (other) g["JoistType"] = "Envelope";
            var env = S(g, "JoistType") == "Envelope";
            var caps = T(now, JoistData).Where(x => S(x, "SectionName") == name).Select(x => new SdbEdits.JoistCapacity(D(x, "SpanLength"), D(x, "TLCap"), D(x, "LLDeflCap"), D(x, "I33"))).ToList();
            var (material, depth, weight, i33) = (S(g, "Material"), D(g, "Depth"), D(g, "UnitWt"), D(g, "AnalysisI33"));
            (double, double, double, double)? envelope = env ? (D(g, "MomCap"), D(g, "ShearCap"), D(g, "MinSpan"), D(g, "MaxSpan")) : null;
            var colour = S(g, "Color") is { Length: > 0 } word ? Color(word) : 16776960;
            return ($" {N(depth)} deep of {material}{(other ? $", {type} read as Envelope, as SAP2000 does" : "")}", (e, to) => e.AddJoistSection(to, material, depth, weight, i33, caps, colour, envelope));
        }
        // New frame and shell sections, like one of the same shape and material.
        var wasFrameSections = ByKey(was, "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName");
        var nowFrameSections = ByKey(now, "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName");
        // A section given another shape, or a steel shape given another fillet radius, is written as a new one of that shape and put in the
        // old one's place, as P7 shows for an I (below; the other shapes have no save of a change, so they are named not proven):
        // single changes test, 2026-12-23. The shapes the loop below makes from the file's own section of that shape stay there.
        bool Reshaped(string name, Dictionary<string, string> r)
        {
            if (!wasFrameSections.TryGetValue(name, out var o) || S(o, "FromFile") == "Yes") return false;
            var shape = S(r, "Shape");
            // A section drawn anew in Section Designer.
            if (shape == "SD Section" && S(r, DrawnColumn).Length > 0) return S(r, DrawnColumn) != S(o, DrawnColumn) || S(r, "Material") != S(o, "Material");
            // A cold formed shape of other sizes: written as a new one of them, in its place (one-file test, 2027-01-02).
            if (shape == S(o, "Shape") && ColdFormedCodes.ContainsKey(shape)) return ColdFormedSizes(shape).Any(x => Num(o, x.Key) != Num(r, x.Key));
            if (TypedAgain(o, r)) return true;
            if (shape == S(o, "Shape")) return shape is "I/Wide Flange" or "Channel" or "Tee" or "Angle" or "Box/Tube" && Num(r, "FilletRadius") > 0 && Num(o, "FilletRadius") != Num(r, "FilletRadius");
            if (shape is "Joist" or "Auto Select" or "Nonprismatic" or "Built Up I" || S(o, "Shape") is "Auto Select" or "Nonprismatic" or "Joist" or "Built Up I") return false;
            return !(ShapeCode(shape) is 1 or 6 or 7 && ShapedFields(ShapeCode(shape)!.Value, r) is not null && wasFrameSections.Values.Any(x => S(x, "Shape") == shape && S(x, "FromFile") != "Yes"));
        }
        foreach (var (name, r) in nowFrameSections.Where(kv => !wasFrameSections.ContainsKey(kv.Key) || Reshaped(kv.Key, kv.Value)))
        {
            var changed = wasFrameSections.ContainsKey(name);
            var key = changed ? "\u0001" + name : name; // the new record's name until it is in the old one's place
            owned.Add(("SectionName", name));
            var shape = S(r, "Shape");
            void InPlace()
            {
                if (!changed)
                {
                    // A new rectangle, circle or trapezoid with modifiers (one renamed in the Engine keeps its 0.7, Model-B's C500X1200, 2026-12-24):
                    // it is made with 1, as the steel shapes are.
                    if (shape is "Rectangular" or "Circle" or "Trapezoidal" && r.Any(x => x.Key.EndsWith("Mod", StringComparison.Ordinal) && x.Value.Length > 0 && D(r, x.Key) != 1))
                        DoSection($"frame section {name}'s modifiers", e => FillNew(e, now, name, "SectionName", t => t.Equals("FRAME SECTION PROPERTIES 01 - GENERAL", StringComparison.OrdinalIgnoreCase), k => k.EndsWith("Mod", StringComparison.Ordinal)));
                    return;
                }
                foreach (var (t, rows) in was.Concat(now).Where(kv => kv.Key.StartsWith("FRAME SECTION PROPERTIES", StringComparison.OrdinalIgnoreCase)).ToList())
                    foreach (var x in rows.Where(x => S(x, "SectionName") == name)) Handled(t, x);
                var mods = new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" }.Select(k => S(r, k).Length > 0 ? D(r, k) : 1).ToArray();
                DoSection($"put it in the place of {name}", e =>
                {
                    e.ReplaceFrameSection(name, key, mods);
                    // SAP2000 26.3 opened and kept one of each of these made of another shape, and an I given a fillet (2026-12-31).
                    if (shape is not ("Angle" or "Box/Tube" or "General" or "Pipe" or "Tee" or "I/Wide Flange" or "Circle" or "Channel")) e.SectionNotProven($"frame section {name} changed to {shape}{(S(wasFrameSections[name], "Shape") == shape ? $" with a fillet radius of {S(r, "FilletRadius")}" : "")}");
                });
            }
            // A steel joist: its own rows 10 and 11 hold what it is (SdbEdits.AddJoistSection, P1 JST1 2026-12-14).
            if (shape == "Joist")
            {
                if (Joist(name) is { } addJoist) DoSection($"add steel joist {name}{addJoist.What}", e => addJoist.Add(e, name));
                continue;
            }
            // An auto select list is added below, once every section it lists is there.
            if (shape is "Auto Select" or "Nonprismatic") continue;
            // A Cover Plated I: its I and plates are its rows of table 07 (SdbEdits.AddCoverPlatedSection, Z3 2026-12-23).
            if (shape == "Built Up I")
            {
                if (CoverPlated(name, r) is { } add) DoSection($"add Cover Plated I {name}", e => add(e, name));
                continue;
            }
            // A section drawn in Section Designer (SdbEdits.AddDrawnSection, SDS 2026-12-24).
            if (shape == "SD Section" && S(r, DrawnColumn).Length > 0)
            {
                var (drawn, ink) = (DrawnOf(r), S(r, "Color"));
                DoSection($"{(changed ? "draw" : "add")} Section Designer section {name} of {drawn.Shapes.Count} shape(s)", e =>
                {
                    e.AddDrawnSection(key, drawn, ink.Length > 0 ? Color(ink) : null);
                    if (!changed) FillNew(e, now, name, "SectionName", t => t.Equals(FrameGeneral, StringComparison.OrdinalIgnoreCase), k => k.EndsWith("Mod", StringComparison.Ordinal));
                });
                InPlace();
                continue;
            }
            // The writer makes a circle from a rectangular concrete section of the same material (SdbEdits.AddCircleSection).
            // Like a section of the same material; else of the same shape in another material, which the writer then sets
            // (Model-B: a 4000Psi rectangle with no 4000Psi section to copy; SAP2000's saves sdb-buttons-2 Q09, Q10).
            Dictionary<string, string>? Like(bool sameMaterial) =>
                (shape is "Circle" or "Trapezoidal" ? wasFrameSections.Values.FirstOrDefault(o => S(o, "Shape") == "Rectangular" && (!sameMaterial || S(o, "Material") == S(r, "Material")) && S(o, "FromFile") != "Yes") : null)
                ?? wasFrameSections.Values.FirstOrDefault(o => S(o, "Shape") == shape && (!sameMaterial || S(o, "Material") == S(r, "Material")) && S(o, "ConcCol") == S(r, "ConcCol") && S(o, "ConcBeam") == S(r, "ConcBeam") && S(o, "FromFile") != "Yes");
            var like = Like(true);
            var material = like is null ? S(r, "Material") : null;
            like ??= Like(false);
            // A channel, tee or angle is a copy of any steel I, tube or pipe record with its shape and fields set (the three P4
            // saved differ from the I CPM-IFIL in the shape, sizes, properties and these fields only).
            if (like is null && (shape is "Channel" or "Tee" or "Angle" or "Double Angle" or "Double Channel" or "General" || ColdFormedCodes.ContainsKey(shape)))
            {
                like = wasFrameSections.Values.FirstOrDefault(o => S(o, "Shape") is "I/Wide Flange" or "Box/Tube" or "Pipe" && S(o, "Material") == S(r, "Material") && S(o, "FromFile") != "Yes");
                material = like is null ? S(r, "Material") : null;
                like ??= wasFrameSections.Values.FirstOrDefault(o => S(o, "Shape") is "I/Wide Flange" or "Box/Tube" or "Pipe" && S(o, "FromFile") != "Yes");
            }
            // An I, a channel, a tee, an angle, a tube, a pipe or a cold formed shape in a file with no steel shape to copy starts from SAP2000's own I record (P19c's CPM-W10, SdbEdits.ISectionSeed).
            if ((like is not null || shape is "I/Wide Flange" or "Channel" or "Tee" or "Angle" or "Double Angle" or "Double Channel" or "Box/Tube" or "Pipe" or "General" || ColdFormedCodes.ContainsKey(shape)) && ShapeCode(shape) is { } code)
            {
                var fields = ShapedFields(code, r);
                if (fields is null && ColdFormedCodes.ContainsKey(shape)) { No($"frame section {name} ({shape}: its sizes are not complete, or leave no flat part between the corners)"); continue; }
                if (fields is null) { No($"frame section {name} ({shape}: {(D(r, "FilletRadius") > 0 ? (shape == "I/Wide Flange" ? "its fillets do not fit between its flanges" : shape == "Pipe" ? "a fillet radius, which a pipe has not" : "its fillets do not fit its plates") : "sizes not complete")})"); continue; }
                var unproven = ShapeUnproven(shape, r);
                var offset = shape is "Cold Formed C" or "Cold Formed Hat" && S(r, "IncludeSCAn") == "No"; // field 76 alone (P5)
                var (from2, colour2) = (like is null ? null : S(like, "SectionName"), S(r, "Color"));
                DoSection($"add {shape} section {name} {(from2 is null ? "from SAP2000's I record" : "like " + from2)}{(material is null ? "" : " in " + material)}", e =>
                {
                    e.AddShapedSection(key, from2, code, fields, colour2.Length > 0 ? Color(colour2) : null, material);
                    if (offset) e.SetShearCentreOffset(key, false);
                    if (shape == "Channel") e.SetShearCentreOffset(key, S(r, "IncludeSCAn") != "No");
                    if (!changed) FillNew(e, now, name, "SectionName", t => t.Equals("FRAME SECTION PROPERTIES 01 - GENERAL", StringComparison.OrdinalIgnoreCase), k => k.EndsWith("Mod", StringComparison.Ordinal));
                    if (unproven is not null) e.SectionNotProven($"frame section {name} ({shape}): {unproven}{RunWorksOut}");
                });
                InPlace();
                continue;
            }
            // A file with no concrete rectangle (SAP2000's own new model has FSEC1 alone): SAP2000's record of one from the shipped file (2027-01-01).
            string? spareBars = null;
            if (like is null && shape is "Rectangular" or "Circle" or "Trapezoidal")
                (like, material, spareBars) = (new() { ["SectionName"] = SdbEdits.SpareRectangle }, S(r, "Material"), T(now, "MATERIAL PROPERTIES 01 - GENERAL").Find(x => S(x, "Type") == "Rebar") is { } bar ? S(bar, "Material") : "");
            void AddRectangular(SdbEdits e, Action add) { if (spareBars is null) add(); else e.WithSpareRectangle(spareBars, add); }
            if (like is null || shape is not ("Rectangular" or "Circle" or "Trapezoidal")) { No($"frame section {name} ({shape}{(like is null ? ": the file has no section of that shape to copy" : "")})"); continue; }
            var from = S(like, "SectionName"); var colour = S(r, "Color");
            if (shape == "Trapezoidal") { var (d, b, bb) = (D(r, "t3"), D(r, "t2"), D(r, "t2b")); DoSection($"add trapezoid section {name} {N(d)} x {N(b)} / {N(bb)} like {from}{(material is null ? "" : " in " + material)}", e => AddRectangular(e, () => e.AddTrapezoidSection(key, from, d, b, bb, colour.Length > 0 ? Color(colour) : null, material)), SapTrapezoidUnproven(d, b, bb) is { } unproven ? $"trapezoid {name}: {unproven}{RunWorksOut}" : null); }
            else if (shape == "Rectangular") { var (d, b) = (D(r, "t3"), D(r, "t2")); DoSection($"add frame section {name} {N(d)} x {N(b)} like {from}{(material is null ? "" : " in " + material)}", e => AddRectangular(e, () => e.AddFrameSection(key, from, d, b, Color(colour), material))); }
            else { var d = D(r, "t3"); DoSection($"add frame section {name} diameter {N(d)} like {from}{(material is null ? "" : " in " + material)}", e => AddRectangular(e, () => e.AddCircleSection(key, from, d, Color(colour), material))); }
            InPlace();
        }
        // Auto select lists, new or changed (their sections, their starting section, their colour; Z6a and Z6b AUTO1, 2026-12-23).
        const string AutoTable = "FRAME SECTION PROPERTIES 04 - AUTO SELECT";
        foreach (var (name, r) in nowFrameSections.Where(kv => S(kv.Value, "Shape") == "Auto Select"))
        {
            List<string> Listed(Dictionary<string, List<Dictionary<string, string>>> t) => [.. T(t, AutoTable).Where(x => S(x, "ListName") == name).Select(x => S(x, "SectionName"))];
            var old = wasFrameSections.GetValueOrDefault(name);
            var (list, start, colour) = (Listed(now), S(r, "StartSection"), S(r, "Color"));
            if (old is not null && (S(old, "Shape") != "Auto Select" || Listed(was).SequenceEqual(list) && S(old, "StartSection") == start)) continue;
            foreach (var x in T(was, AutoTable).Concat(T(now, AutoTable)).Where(x => S(x, "ListName") == name)) Handled(AutoTable, x);
            Handled("FRAME SECTION PROPERTIES 01 - GENERAL", r); if (old is not null) Handled("FRAME SECTION PROPERTIES 01 - GENERAL", old);
            if (S(r, "AutoType") is not ("" or "Steel")) { No($"auto select list {name} of type {S(r, "AutoType")}"); continue; }
            DoSection($"{(old is null ? "add" : "change")} auto select list {name}: {string.Join(", ", list)}{(start.Length > 0 ? ", starting from " + start : "")}", e => e.SetAutoSelect(name, list, start.Length > 0 ? start : null, colour.Length > 0 ? Color(colour) : null));
        }
        // Nonprismatic sections, new or changed: their parts, colour and notes (B-sets-5 NPA, 2026-12-31).
        const string PartTable = "FRAME SECTION PROPERTIES 05 - NONPRISMATIC";
        foreach (var (name, r) in nowFrameSections.Where(kv => S(kv.Value, "Shape") == "Nonprismatic"))
        {
            List<Dictionary<string, string>> Parts(Dictionary<string, List<Dictionary<string, string>>> t) => T(t, PartTable).Where(x => S(x, "SectionName") == name).ToList();
            var old = wasFrameSections.GetValueOrDefault(name);
            var (parts, before) = (Parts(now), Parts(was));
            if (old is not null && (S(old, "Shape") != "Nonprismatic" || parts.Select(Row).SequenceEqual(before.Select(Row)))) continue;
            foreach (var x in parts.Concat(before)) Handled(PartTable, x);
            Handled("FRAME SECTION PROPERTIES 01 - GENERAL", r); if (old is not null) Handled("FRAME SECTION PROPERTIES 01 - GENERAL", old);
            var made = new List<SdbEdits.NonprismaticPart>();
            foreach (var p in parts)
            {
                static long Code((long Number, string Word)[] words, string word) => word.Length == 0 ? words[0].Number : Array.Find(words, w => w.Word.Equals(word, StringComparison.OrdinalIgnoreCase)).Number;
                var kind = Code(SdbModel.NonprismaticLengths, S(p, "LengthType"));
                made.Add(new(S(p, "StartSect"), S(p, "EndSect"), kind, S(p, kind == 2 ? "AbsLength" : "VarLength").Length > 0 ? D(p, kind == 2 ? "AbsLength" : "VarLength") : 0, Code(SdbModel.NonprismaticVariations, S(p, "EI33Var")), Code(SdbModel.NonprismaticVariations, S(p, "EI22Var"))));
            }
            if (made.Count == 0 || made.Exists(p => p.LengthType == 0 || p.EI33 == 0 || p.EI22 == 0 || !(p.Length > 0))) { No($"nonprismatic section {name}, whose parts are not complete"); continue; }
            var (colour, notes) = (S(r, "Color"), S(r, "Notes"));
            DoSection($"{(old is null ? "add" : "change")} nonprismatic section {name} of {made.Count} part{(made.Count == 1 ? "" : "s")}", e => e.SetNonprismatic(name, made, colour.Length > 0 ? Color(colour) : null, notes));
        }
        // A Cover Plated I changed (another I, plate or yield stress): written as a new one put in its own place.
        foreach (var (name, r) in nowFrameSections.Where(kv => S(kv.Value, "Shape") == "Built Up I" && wasFrameSections.TryGetValue(kv.Key, out var o) && S(o, "FromFile") != "Yes"))
        {
            string Text(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("|", T(t, CoverTable).Where(x => S(x, "SectionName") == name).Select(Row));
            if (S(wasFrameSections[name], "Shape") == "Built Up I" && Text(was) == Text(now)) continue;
            owned.Add(("SectionName", name));
            if (CoverPlated(name, r) is not { } add) continue;
            foreach (var (t, rows) in was.Concat(now).Where(kv => kv.Key.StartsWith("FRAME SECTION PROPERTIES", StringComparison.OrdinalIgnoreCase)).ToList())
                foreach (var x in rows.Where(x => S(x, "SectionName") == name)) Handled(t, x);
            var mods = new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" }.Select(k => S(r, k) is { Length: > 0 } ? D(r, k) : 1).ToArray();
            DoSection($"change Cover Plated I {name}", e => { add(e, "\u0001" + name); e.ReplaceFrameSection(name, "\u0001" + name, mods); });
        }
        // A steel joist changed (its type, sizes or capacities): written as a new one put in its own place.
        foreach (var (name, r) in nowFrameSections.Where(kv => S(kv.Value, "Shape") == "Joist" && wasFrameSections.TryGetValue(kv.Key, out var o) && S(o, "Shape") == "Joist"))
        {
            string Text(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("|", new[] { JoistGeneral, JoistData }.SelectMany(x => T(t, x)).Where(x => S(x, "SectionName") == name).Select(Row));
            if (Text(was) == Text(now) || Joist(name) is not { } change) continue;
            foreach (var (t, rows) in new[] { was, now }.SelectMany(x => new[] { (JoistGeneral, T(x, JoistGeneral)), (JoistData, T(x, JoistData)) }))
                foreach (var x in rows.Where(x => S(x, "SectionName") == name)) Handled(t, x);
            DoSection($"change steel joist {name}{change.What}", e => e.ChangeJoist(name, temp => change.Add(e, temp)));
        }
        // An existing section given another steel shape (P7, pc-captures/sap-forms 2026-12-14: TRANSVERSE BEAMS, a concrete
        // rectangle, set to an I 0.5/0.2/0.016/0.01 of A992Fy50 with I3 modifier 0.9): SAP2000 keeps the place and the name,
        // and the record is a new I section's (GUID and notes cleared, the concrete data gone). Written as a new section of
        // that shape put in the old one's place, its modifiers and colour the row's.
        foreach (var (name, r) in nowFrameSections.Where(kv => wasFrameSections.TryGetValue(kv.Key, out var o) && S(o, "Shape") != S(kv.Value, "Shape") && S(o, "FromFile") != "Yes"))
        {
            var shape = S(r, "Shape");
            if (ShapeCode(shape) is not ({ } code and (1 or 6 or 7)) || Reshaped(name, r)) continue;
            var like = wasFrameSections.Values.FirstOrDefault(o => S(o, "Shape") == shape && S(o, "Material") == S(r, "Material") && S(o, "FromFile") != "Yes");
            var material = like is null ? S(r, "Material") : null;
            like ??= wasFrameSections.Values.FirstOrDefault(o => S(o, "Shape") == shape && S(o, "FromFile") != "Yes");
            var fields = like is null ? null : ShapedFields(code, r);
            if (like is null || fields is null) continue;
            owned.Add(("SectionName", name));
            foreach (var (t, rows) in was.Concat(now).Where(kv => kv.Key.StartsWith("FRAME SECTION PROPERTIES", StringComparison.OrdinalIgnoreCase)).ToList())
                foreach (var x in rows.Where(x => S(x, "SectionName") == name)) Handled(t, x);
            var mods = new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" }.Select(k => S(r, k) is { Length: > 0 } v && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : 1).ToArray();
            var (from, colour) = (S(like, "SectionName"), S(r, "Color"));
            var temp = "\u0001" + name;
            DoSection($"change frame section {name} to {shape} like {from}{(material is null ? "" : " in " + material)}", e =>
            {
                e.AddShapedSection(temp, from, code, fields, colour.Length > 0 ? Color(colour) : null, material);
                e.ReplaceFrameSection(name, temp, mods);
            });
        }
        foreach (var name in wasFrameSections.Keys.Where(n => !nowFrameSections.ContainsKey(n))) { owned.Add(("SectionName", name)); Delete($"delete frame section {name}", e => e.DeleteFrameSection(name)); }
        var wasShells = ByKey(was, "AREA SECTION PROPERTIES", "Section");
        foreach (var (name, r) in ByKey(now, "AREA SECTION PROPERTIES", "Section").Where(kv => !wasShells.ContainsKey(kv.Key)))
        {
            owned.Add(("Section", name));
            var like = wasShells.Values.FirstOrDefault(o => S(o, "Type") == S(r, "Type") && S(o, "Material") == S(r, "Material") && S(o, "AreaType") == S(r, "AreaType"));
            var material = like is null ? S(r, "Material") : null;   // another material: sdb-buttons-2 Q11
            like ??= wasShells.Values.FirstOrDefault(o => S(o, "Type") == S(r, "Type") && S(o, "AreaType") == S(r, "AreaType"));
            // A shell type the file has none of (Plate-Thick, Shell-Thick or Membrane on P01, define_table_rows CPM-PLATE, 0.4.113
            // SAP2000 report bug 2): a copy of a shell section of another learnt type, its Type and DrillDOF set as SAP2000's
            // P15a has them (pc-captures/sap-forms/P15, 2026-12-15); Plate-Thin and the other drilling setting as DB has them (2026-12-23).
            var learnt = SdbEdits.ShellTypes.TryGetValue(S(r, "Type"), out var kind) && S(r, "AreaType") == "Shell";
            if (like is null && learnt)
            {
                bool Learnt(Dictionary<string, string> o) => S(o, "AreaType") == "Shell" && SdbEdits.ShellTypes.ContainsKey(S(o, "Type"));
                like = wasShells.Values.FirstOrDefault(o => Learnt(o) && S(o, "Material") == S(r, "Material"));
                material = like is null ? S(r, "Material") : null;
                like ??= wasShells.Values.FirstOrDefault(Learnt);
            }
            // A plane or asolid section (DB-PS, DB-PN, DB-AS, DB-AS2, 2026-12-23), from any area section of the file.
            if (S(r, "AreaType") is "Plane" or "Asolid")
            {
                if (S(r, "CoordSys") is not ("" or "GLOBAL")) { No($"asolid section {name} in the coordinate system {S(r, "CoordSys")}"); continue; }
                like = wasShells.Values.FirstOrDefault(o => S(o, "Material") == S(r, "Material")) ?? wasShells.Values.FirstOrDefault();
                if (like is null) { No($"area section {name} in a file with no area section"); continue; }
                var (planeFrom, asolid) = (S(like, "Section"), S(r, "AreaType") == "Asolid");
                var (kindWord, size, angle, modes) = (asolid ? "Asolid" : S(r, "Type"), asolid ? D(r, "Arc") : D(r, "Thickness"), S(r, "MatAngle").Length > 0 ? D(r, "MatAngle") : 0, S(r, "InComp") != "No");
                DoSection($"add {kindWord} section {name} {N(size)} like {planeFrom}", e =>
                {
                    e.AddPlaneSection(name, planeFrom, kindWord, size, angle, modes, S(r, "Color") is { Length: > 0 } pc ? Color(pc) : null, S(r, "Material"));
                    AreaMods(e, name, r);
                });
                continue;
            }
            // A file with no area section at all: SAP2000's own thin shell from the shipped file, given this type.
            var spare = like is null && learnt && wasShells.Count == 0;
            if (spare) like = new() { ["Section"] = SdbEdits.SpareShell, ["Type"] = "Shell-Thin" };
            if (like is null) { No($"shell section {name} ({S(r, "AreaType")}, {S(r, "Type")}; Define > Section Properties > Area Sections: the file has no {S(r, "Type")} section to copy and no SAP2000 26.3 save shows one made)"); continue; }
            if (learnt && S(r, "DrillDOF") == "Yes" && kind.Drill == 0) { No($"shell section {name} ({S(r, "Type")} with DrillDOF Yes, which SAP2000 does not keep)"); continue; }
            bool? drill = S(r, "DrillDOF") is { Length: > 0 } dof ? dof == "Yes" : null;
            // Membrane and bending thicknesses that differ: P15a CPM-STHK2, 0.3 and 0.27. A row with no colour keeps the copy's,
            // as a new frame section does: SAP2000's own pick for none (P15a Cyan, Red, Magenta, Yellow) follows no rule learnt.
            var from = S(like, "Section"); var t = D(r, "Thickness"); var bend = S(r, "BendThick").Length > 0 ? D(r, "BendThick") : t; var colour = S(r, "Color");
            var type = learnt && S(r, "Type") != S(like, "Type") ? S(r, "Type") : null;
            DoSection($"add shell section {name}{(type is null ? "" : " " + type)} {N(t)}{(bend == t ? "" : "/" + N(bend))} like {from}{(material is null ? "" : " in " + material)}", e =>
            {
                void Add() => e.AddShellSection(name, from, type, t, bend, colour.Length > 0 ? Color(colour) : null, material, drill);
                if (spare) e.WithSpareShell(t, Add); else Add();
                // Its reinforcement for concrete shell design and its time-dependent size (2026-12-30).
                // Twice: a cover and a user's own size have a place in the row only once the choice before them is in.
                // One the Engine gives none has None and Default, whatever the section it is a copy of has (2513, a wall in CSI's own example, 2027-01-02).
                const string design = "AREA SECTION PROPERTY DESIGN PARAMETERS";
                var wanted = now.GetValueOrDefault(design)?.Exists(x => S(x, "Section") == name) == true ? now : new(now, now.Comparer) { [design] = [new(StringComparer.OrdinalIgnoreCase) { ["Section"] = name, ["RebarMat"] = "None", ["RebarOpt"] = "Default" }] };
                for (var pass = 0; pass < 2; pass++)
                    FillNew(e, wanted, name, "Section", t => t.ToUpperInvariant() is "AREA SECTION PROPERTY DESIGN PARAMETERS" or "AREA SECTION PROPERTY - TIME DEPENDENT", k => k is not ("Section" or "GUID"));
                AreaMods(e, name, r);
            });
        }
        // An area section given another type: its Type and the drilling freedom that goes with it, each where DB's and P15a's new sections
        // have it. SC1g's slab changed from one shell type to another in SAP2000 has only its Type changed, so those are proven; one
        // made or no longer layered, plane or asolid is named not proven (single changes test, 2026-12-23).
        foreach (var (name, r) in ByKey(now, "AREA SECTION PROPERTIES", "Section"))
        {
            if (!wasShells.TryGetValue(name, out var o) || S(o, "Type") == S(r, "Type") && S(o, "AreaType") == S(r, "AreaType")) continue;
            var (type, plane) = (S(r, "Type"), S(r, "AreaType") is "Plane" or "Asolid");
            if (!plane && !SdbEdits.ShellTypes.ContainsKey(type) || plane && S(r, "CoordSys") is not ("" or "GLOBAL")) continue;
            // A plate, a layered shell, a plane and an asolid have no drilling freedom in SAP2000's tables.
            if (type.StartsWith("Plate", StringComparison.Ordinal) || type == "Shell-Layered" || plane) r.Remove("DrillDOF");
            Handled("AREA SECTION PROPERTIES", o); Handled("AREA SECTION PROPERTIES", r);
            // A layered shell given another type loses its layers, in SAP2000 too (R05 of 2026-12-31).
            if (S(o, "Type") == "Shell-Layered" && type != "Shell-Layered") foreach (var layer in T(was, "AREA SECTION PROPERTY LAYERS").Where(x => S(x, "Section") == name)) Handled("AREA SECTION PROPERTY LAYERS", layer);
            double Or(string k, double other) => S(r, k).Length > 0 ? D(r, k) : other;
            DoSection($"area section {name} changed to {(S(r, "AreaType") == "Asolid" ? "Asolid" : type)}", e =>
            {
                var temp = "\u0001" + name;
                long? colour = S(r, "Color") is { Length: > 0 } word ? Color(word) : null;
                if (plane) e.AddPlaneSection(temp, name, S(r, "AreaType") == "Asolid" ? "Asolid" : type, S(r, "AreaType") == "Asolid" ? D(r, "Arc") : D(r, "Thickness"), Or("MatAngle", 0), S(r, "InComp") != "No", colour, S(r, "Material"));
                else e.AddShellSection(temp, name, type, D(r, "Thickness"), Or("BendThick", D(r, "Thickness")), colour, S(r, "Material"), S(r, "DrillDOF") is { Length: > 0 } dof ? dof == "Yes" : null);
                e.ReplaceAreaSection(name, temp, S(r, "Notes"), plane ? null : Or("MatAngle", 0));
                AreaMods(e, name, r);
                // SAP2000 26.3's own changes from each of these kinds to another are the same record (R05 of 2026-12-31), so no kind is named not proven.
            });
        }
        foreach (var name in wasShells.Keys.Where(n => !ByKey(now, "AREA SECTION PROPERTIES", "Section").ContainsKey(n))) { owned.Add(("Section", name)); Delete($"delete area section {name}", e => e.DeleteShellSection(name)); }
        // The layers of a layered shell, new or changed (S09, SdbEdits.SetShellLayers).
        foreach (var section in T(now, "AREA SECTION PROPERTY LAYERS").Select(r => S(r, "Section")).Distinct())
        {
            List<Dictionary<string, string>> Layers(Dictionary<string, List<Dictionary<string, string>>> t) => [.. T(t, "AREA SECTION PROPERTY LAYERS").Where(r => S(r, "Section") == section)];
            var (had, has) = (Layers(was), Layers(now));
            if (had.Select(Row).SequenceEqual(has.Select(Row))) continue;
            foreach (var r in had.Concat(has)) Handled("AREA SECTION PROPERTY LAYERS", r);
            if (has.Find(r => S(r, "MatBehave") is not ("" or "Directional" or "Coupled")) is { } other) { No($"layer {S(other, "LayerName")} of section {section} with material behaviour {S(other, "MatBehave")}"); continue; }
            var layers = has.Select(r => new SdbEdits.ShellLayer(S(r, "LayerName"), D(r, "Distance"), D(r, "Thickness"), S(r, "Type"), (int)D(r, "NumIntPts"), S(r, "Material"), D(r, "MatAngle"), S(r, "S11Opt"), S(r, "S22Opt"), S(r, "S12Opt"), S(r, "MatBehave") == "Coupled")).ToList();
            DoSection($"the {layers.Count} layers of section {section}", e => e.SetShellLayers(section, layers));
        }
        // Named property sets, new or changed (S01). Nothing refers to one: SAP2000 copies its values to an object.
        foreach (var (table, area) in new[] { ("FRAME PROPERTY MODIFIER DEFINITIONS", false), ("AREA STIFFNESS MODIFIER DEFINITIONS", true), ("FRAME RELEASE DEFINITIONS", false) })
        {
            var had = ByKey(was, table, "Name");
            foreach (var (name, r) in ByKey(now, table, "Name"))
            {
                if (had.TryGetValue(name, out var old) && Row(old) == Row(r)) continue;
                if (old is not null) Handled(table, old);
                Handled(table, r);
                if (table.StartsWith("FRAME RELEASE", StringComparison.Ordinal))
                {
                    bool Free(string f) => S(r, f).Equals("Yes", StringComparison.OrdinalIgnoreCase);
                    var six = SdbEdits.ReleaseWords.Select(w => (Free(w + "I"), Free(w + "J"), S(r, $"Stiff{w}I").Length > 0 ? D(r, $"Stiff{w}I") : 0, S(r, $"Stiff{w}J").Length > 0 ? D(r, $"Stiff{w}J") : 0)).ToArray();
                    Do($"named release set {name}", e => e.SetNamedReleases(name, six));
                }
                else
                {
                    var values = (area ? SdbEdits.AreaModifierFields : SdbEdits.FrameModifierFields).Select(f => S(r, f).Length > 0 ? D(r, f) : 1).ToArray();
                    Do($"named {(area ? "area" : "frame")} modifier set {name}", e => e.SetNamedModifiers(name, area, values));
                }
            }
        }
        // New tendon sections (by strand area, as PropTendon.SetProp option 1 saves them: sdb-buttons-2 Q12).
        var wasTendons = ByKey(was, "TENDON SECTION DEFINITIONS", "TendonSect");
        // A deleted tendon section (P15g CPM-TS, X8b; SdbEdits.DeleteTendonSection, no tendon using it).
        foreach (var (name, r) in wasTendons.Where(kv => !ByKey(now, "TENDON SECTION DEFINITIONS", "TendonSect").ContainsKey(kv.Key)))
        {
            Handled("TENDON SECTION DEFINITIONS", r);
            if (T(now, "TENDON SECTION ASSIGNMENTS").Any(x => S(x, "TendonSect") == name)) No($"deleting tendon section {name}, which a tendon uses");
            else Delete($"delete tendon section {name}", e => e.DeleteTendonSection(name));
        }
        foreach (var (name, r) in ByKey(now, "TENDON SECTION DEFINITIONS", "TendonSect").Where(kv => !wasTendons.ContainsKey(kv.Key)))
        {
            Handled("TENDON SECTION DEFINITIONS", r);
            // A row that leaves out ModelOpt, PreType or Specify is the strand-area kind PropTendon.SetProp option 1 makes; the others are
            // DB-T2 to DB-T4 (2026-12-23).
            if (S(r, "Specify") is not ("" or "Area" or "Diameter") || S(r, "ModelOpt") is not ("" or "Loads" or "Elements") || S(r, "PreType") is not ("" or "Prestress" or "Post Tension")) { No($"tendon section {name} ({Row(r)})"); continue; }
            var area = D(r, "Area");
            var material = T(was, "MATERIAL PROPERTIES 01 - GENERAL").Select(m => S(m, "Material")).FirstOrDefault(m => m.Equals(S(r, "Material"), StringComparison.OrdinalIgnoreCase)) ?? S(r, "Material");
            // Its colour, when the row names one (P19f: SAP2000 gave CPM-T17 Cyan); Gray8Dark otherwise, as Q12 saved it.
            long tc;
            try { tc = S(r, "Color") is { Length: > 0 } tw ? Color(tw) : 8421504; } catch (InvalidDataException) { No($"tendon section {name}'s colour {S(r, "Color")}"); continue; }
            DoSection($"add tendon section {name} {N(area)} of {material}", e => e.AddTendonSection(name, material, area, tc, S(r, "ModelOpt") == "Elements", S(r, "PreType") != "Prestress", S(r, "Specify") == "Diameter", RodMods(r)));
        }
        // New cable sections by area, as PropCable.SetProp saves them (sap-kinds-am C01, 2026-12-06).
        var wasCables = ByKey(was, "CABLE SECTION DEFINITIONS", "CableSect");
        // One the Engine deleted, as a tendon section is above; no save of it is known, so it is named not proven (one-file test, 2027-01-02).
        foreach (var (name, r) in wasCables.Where(kv => !ByKey(now, "CABLE SECTION DEFINITIONS", "CableSect").ContainsKey(kv.Key)))
        {
            Handled("CABLE SECTION DEFINITIONS", r);
            Delete($"delete cable section {name}", e => e.DeleteCableSection(name));
        }
        foreach (var (name, r) in ByKey(now, "CABLE SECTION DEFINITIONS", "CableSect").Where(kv => !wasCables.ContainsKey(kv.Key)))
        {
            Handled("CABLE SECTION DEFINITIONS", r);
            var area = S(r, "Specify") == "Diameter" && D(r, "Area") <= 0 ? Math.PI * D(r, "Diameter") * D(r, "Diameter") / 4 : D(r, "Area");
            if (area <= 0) { No($"cable section {name} with no area"); continue; }
            var material = T(was, "MATERIAL PROPERTIES 01 - GENERAL").Select(m => S(m, "Material")).FirstOrDefault(m => m.Equals(S(r, "Material"), StringComparison.OrdinalIgnoreCase)) ?? S(r, "Material");
            // Its colour, when the row names one (X9a, 2026-12-22: Yellow and Gray8Dark); red otherwise, as C01 saved it.
            long cc;
            try { cc = S(r, "Color") is { Length: > 0 } cw ? Color(cw) : 255; } catch (InvalidDataException) { No($"cable section {name}'s colour {S(r, "Color")}"); continue; }
            DoSection($"add cable section {name} {N(area)} of {material}", e => e.AddCableSection(name, material, area, cc, RodMods(r), S(r, "Specify") == "Diameter"));
        }

        // A tendon or cable section the file has, changed in its form (Model Tendon as Loads or as Elements, material, size, colour,
        // modifiers): the record keeps its place, so the tendons and cables that use it stay on it (form check 2026-12-23).
        foreach (var (table, key, tendon) in new[] { ("TENDON SECTION DEFINITIONS", "TendonSect", true), ("CABLE SECTION DEFINITIONS", "CableSect", false) })
            foreach (var (name, r) in ByKey(now, table, key))
            {
                if (!ByKey(was, table, key).TryGetValue(name, out var old) || Row(old) == Row(r)) continue;
                var what = $"{(tendon ? "tendon" : "cable")} section {name}";
                var fields = old.Keys.Union(r.Keys, StringComparer.OrdinalIgnoreCase).Where(k => k is not ("GUID" or "Notes" or "TorsConst" or "I" or "AS") && Value(S(old, k)) != Value(S(r, k))).ToList(); // its notes: NotesTyped
                var area = S(r, "Specify") == "Diameter" && D(r, "Area") <= 0 ? Math.PI * D(r, "Diameter") * D(r, "Diameter") / 4 : D(r, "Area");
                Handled(table, old);
                Handled(table, r);
                if (S(r, "Specify") is not ("" or "Area" or "Diameter") || S(r, "ModelOpt") is not ("" or "Loads" or "Elements") || S(r, "PreType") is not ("" or "Prestress" or "Post Tension") || area <= 0) { No($"{what} ({Row(r)})"); continue; }
                string Either(string k) => S(r, k).Length > 0 ? S(r, k) : S(old, k);
                var material = T(was, "MATERIAL PROPERTIES 01 - GENERAL").Concat(T(now, "MATERIAL PROPERTIES 01 - GENERAL")).Select(m => S(m, "Material")).FirstOrDefault(m => m.Equals(S(r, "Material"), StringComparison.OrdinalIgnoreCase)) ?? S(r, "Material");
                long color;
                try { color = Color(Either("Color")); } catch (InvalidDataException) { No($"{what}'s colour {S(r, "Color")}"); continue; }
                DoSection($"{what}: {string.Join(", ", fields.Select(k => $"{k} {S(old, k)} -> {S(r, k)}"))}",
                    e => e.ChangeRodSection(tendon, name, material, area, Either("Specify") == "Diameter", color, RodMods(r), Either("ModelOpt") == "Elements", Either("PreType") != "Prestress"));
            }

        // The eight modifiers of a cable or tendon section's row, 1 where it leaves one out (DB-CB1, DB-T4, 2026-12-23).
        static double[] RodMods(Dictionary<string, string> r) => [.. new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" }.Select(k => S(r, k).Length > 0 ? D(r, k) : 1)];
        // An area section's modifiers where its row gives any: a copied section has the ones of the section it is like.
        static void AreaMods(SdbEdits e, string name, Dictionary<string, string> r)
        {
            string[] words = ["F11Mod", "F22Mod", "F12Mod", "M11Mod", "M22Mod", "M12Mod", "V13Mod", "V23Mod", "MMod", "WMod"];
            if (words.Any(k => S(r, k).Length > 0)) e.SetAreaSectionModifiers(name, [.. words.Select(k => S(r, k).Length > 0 ? D(r, k) : 1)]);
        }
        // New cables between two joints, as CableObj.AddByCoord and SetCableData save them (sap-kinds-am C02, C03, 2026-12-06).
        // A cable's whole shape: segments, added weight, projected load (P22e, P22f) and the form's two switches (F3, 2026-12-22).
        void CableShape(string name, Dictionary<string, string> r, string type, double value)
        {
            var (segments, added, projected, deformed, frames) = (S(r, "NumSegs").Length > 0 ? (int)D(r, "NumSegs") : 1, Z(r, "AddedWt"), Z(r, "ProjLoad"), Yes(r, "UseDefGeom"), Yes(r, "UseFrames"));
            Do($"cable {name}: shape {type} {N(value)}, {segments} segments, added weight {N(added)}, projected load {N(projected)}{(deformed ? ", deformed geometry" : "")}{(frames ? ", straight frame objects" : "")}",
                e => e.SetCableShape(name, type, value, segments, added, projected, deformed, frames));
        }
        foreach (var (name, r) in nowCablesDrawn)
        {
            Handled("CONNECTIVITY - CABLE", r);
            Dictionary<string, string>? One(string table) => T(now, table).FirstOrDefault(x => S(x, "Cable") == name);
            if (wasCablesDrawn.TryGetValue(name, out var had))
            {
                Handled("CONNECTIVITY - CABLE", had);
                // Reverse: EditFrame.ChangeConnectivity(cable, J, I) swaps the joints and works both axes tables again,
                // nothing else (P15i CPM-CAB4 from P15h, 2026-12-16), as for a frame (SdbEdits.ReverseCable).
                if (S(had, "JointI") == S(r, "JointJ") && S(had, "JointJ") == S(r, "JointI")) Do($"reverse cable {name} (joint {S(r, "JointI")} to {S(r, "JointJ")})", e => e.ReverseCable(name));
                else if (S(had, "JointI") != S(r, "JointI") || S(had, "JointJ") != S(r, "JointJ")) No($"a change to cable {name}");
                // Another section (X9b, 2026-12-22): SdbEdits.SetCableSection, before a shape worked out with it.
                if (T(was, "CABLE SECTION ASSIGNMENTS").FirstOrDefault(x => S(x, "Cable") == name) is { } sectWas && One("CABLE SECTION ASSIGNMENTS") is { } sectNow && Row(sectWas) != Row(sectNow))
                {
                    Handled("CABLE SECTION ASSIGNMENTS", sectWas);
                    Handled("CABLE SECTION ASSIGNMENTS", sectNow);
                    if (S(sectWas, "MatProp") != S(sectNow, "MatProp")) Do($"cable {name}: material overwrite {S(sectNow, "MatProp")}", e => { e.SetCableMaterial(name, S(sectNow, "MatProp")); });
                    if (S(sectWas, "CableSect") != S(sectNow, "CableSect")) Do($"cable {name}: section {S(sectNow, "CableSect")}", e => e.SetCableSection(name, S(sectNow, "CableSect")));
                }
                // A new shape on a cable already there, as CableObj.SetCableData writes it (CableShapeChanged).
                var before = T(was, "CABLE SHAPE DATA").FirstOrDefault(x => S(x, "Cable") == name);
                var after = One("CABLE SHAPE DATA");
                if (after is not null)
                {
                    Handled("CABLE SHAPE DATA", after);
                    if (before is not null) Handled("CABLE SHAPE DATA", before);
                    if (CableShapeChanged(before, after) is { } given)
                    {
                        // Segments, added weight and projected load (P15i, P22e, P22f, 2026-12-17): SdbEdits.SetCableShape.
                        if (S(after, "NumSegs") is { Length: > 0 } segs && !(D(after, "NumSegs") >= 1)) No($"cable {name} in {segs} segments");
                        else CableShape(name, after, S(after, "CableType"), given);
                    }
                }
                continue;
            }
            var sect = One("CABLE SECTION ASSIGNMENTS");
            var shape = One("CABLE SHAPE DATA");
            var stations = One("CABLE OUTPUT STATION ASSIGNMENTS");
            if (sect is null || S(sect, "MatProp") is not ("" or "Default" or "DEFAULT")) { No($"cable {name} with no section or with a material overwrite"); continue; }
            var type = shape is null ? "Undeformed Length" : S(shape, "CableType");
            var field = CableField(type) ?? "UnDefLength";
            var (ji, jj) = (S(r, "JointI"), S(r, "JointJ"));
            var length = T(now, "JOINT COORDINATES").Where(x => S(x, "Joint") == ji || S(x, "Joint") == jj).ToList() is { Count: 2 } ends
                ? Math.Sqrt(Math.Pow(D(ends[0], "XorR") - D(ends[1], "XorR"), 2) + Math.Pow(D(ends[0], "Y") - D(ends[1], "Y"), 2) + Math.Pow(D(ends[0], "Z") - D(ends[1], "Z"), 2)) : 0;
            var value = shape is not null && S(shape, field).Length > 0 ? D(shape, field) : field == "UnDefRelLen" ? 1 : length;
            // Anything but one segment of the cable's own weight is set on the new cable after it is added, as on one the file has.
            var shaped = shape is not null && (S(shape, "NumSegs") is not ("" or "1") || Z(shape, "AddedWt") != 0 || Z(shape, "ProjLoad") != 0 || Yes(shape, "UseDefGeom") || Yes(shape, "UseFrames"));
            if (shaped && S(shape!, "NumSegs").Length > 0 && !(D(shape!, "NumSegs") >= 1)) { No($"cable {name} in {S(shape!, "NumSegs")} segments"); continue; }
            if (stations is not null && (S(stations, "StationType") is not ("" or "MinNumSta") || S(stations, "AddAtElmInt") is "No" or "NO" || S(stations, "AddAtPtLoad") is "No" or "NO")) { No($"cable {name}'s output stations {Row(stations)}"); continue; }
            var min = stations is not null && S(stations, "MinNumSta").Length > 0 ? (long)D(stations, "MinNumSta") : 3;
            foreach (var t in new[] { "CABLE SECTION ASSIGNMENTS", "CABLE SHAPE DATA", "CABLE OUTPUT STATION ASSIGNMENTS" })
                foreach (var x in T(now, t).Where(x => S(x, "Cable") == name)) Handled(t, x);
            var section = S(sect, "CableSect");
            Draw($"add cable {name} from {ji} to {jj} ({section}, {type} {N(value)})", e => e.AddCable(name, ji, jj, section, type, value, min));
            if (shaped) CableShape(name, shape!, type, value);
        }

        // New lanes along frames, as the Lane Definition Data import saves them (sap-kinds-am L01/L02, 2026-12-06).
        var wasLanes = Groups(was, "LANE DEFINITION DATA", "Lane");
        static List<(string, double, double)> LaneFrames(List<Dictionary<string, string>> rows) => rows.Select(x => (S(x, "Frame"), D(x, "Offset"), D(x, "Width"))).ToList();
        foreach (var (name, rows) in Groups(now, "LANE DEFINITION DATA", "Lane"))
        {
            rows.ForEach(x => Handled("LANE DEFINITION DATA", x));
            // SAP2000 puts a lane's discretization on its first row (S02); a new lane has 3, 3, 1/4 of the span and 1/10 of the lane (L01).
            var first = rows[0];
            (double Along, double Across, bool Span, double SpanFac, bool Lane, double LaneFac) Disc(Dictionary<string, string> r) => (D(r, "DiscAlong"), D(r, "DiscAcross"),
                S(r, "DiscSpan") == "Yes", S(r, "DiscSpanFac").Length > 0 ? D(r, "DiscSpanFac") : 4, S(r, "DiscLane") != "No", S(r, "DiscLaneFac").Length > 0 ? D(r, "DiscLaneFac") : 10);
            long Tint(Dictionary<string, string> r) => SdbModel.Colors.FirstOrDefault(c => c.Value.Equals(S(r, "Color"), StringComparison.OrdinalIgnoreCase)) is { Value: not null } c ? c.Key : -1;
            static (string Group, bool Left, bool Right) Edges(Dictionary<string, string> r) => (S(r, "LoadGroup") is { Length: > 0 } g ? g : "Default", S(r, "LeftType").Equals("Exterior", StringComparison.OrdinalIgnoreCase), S(r, "RightType").Equals("Exterior", StringComparison.OrdinalIgnoreCase));
            var edges = Edges(first);
            void Data() { var d = Disc(first); var color = Tint(first); if (color < 0) No($"lane {name} in the color {S(first, "Color")}"); else Do($"lane {name}'s discretization and color", e => e.SetLaneData(name, d.Along, d.Across, d.Span, d.SpanFac, d.Lane, d.LaneFac, color, edges.Group, edges.Left, edges.Right)); }
            if (wasLanes.TryGetValue(name, out var had))
            {
                had.ForEach(x => Handled("LANE DEFINITION DATA", x));
                if (Disc(had[0]) != Disc(first) || Edges(had[0]) != edges || S(had[0], "Color") != S(first, "Color")) Data();
                if (had.Count != rows.Count || had.Zip(rows).Any(p => S(p.First, "Frame") != S(p.Second, "Frame") || D(p.First, "Offset") != D(p.Second, "Offset") || D(p.First, "Width") != D(p.Second, "Width"))) { var frames = LaneFrames(rows); Do($"lane {name}: now on {string.Join(", ", frames.Select(f => f.Item1))}", e => e.SetLaneFrames(name, frames)); }
                continue;
            }
            if (rows.Any(x => S(x, "LaneFrom") is not ("" or "Frame"))) { No($"lane {name}, from {S(rows[0], "LaneFrom")}"); continue; }
            var laneFrames = LaneFrames(rows);
            Do($"add lane {name} on {string.Join(", ", laneFrames.Select(f => f.Item1))}", e => e.AddLane(name, laneFrames));
            var made = Math.Max(0, Groups(now, "LANE DEFINITION DATA", "Lane").Keys.ToList().IndexOf(name)) % SdbEdits.LaneColors.Length;
            if (Disc(first) != (3, 3, true, 4, true, 10) || edges != ("Default", false, false) || Tint(first) != SdbEdits.LaneColors[made]) Data();
        }
        // A deleted lane (P16b: the model's only lane; SdbEdits.DeleteLane refuses one while others stay).
        foreach (var (name, rows) in wasLanes.Where(kv => !Groups(now, "LANE DEFINITION DATA", "Lane").ContainsKey(kv.Key))) { rows.ForEach(x => Handled("LANE DEFINITION DATA", x)); Delete($"delete lane {name}", e => e.DeleteLane(name)); }

        // Standard vehicles (P1, pc-captures/tonight 2026-12-14: HL-93K at scale 1): SAP2000 makes a class of the vehicle's
        // name with it at scale 1, which AsExported adds to the Engine's side; any other vehicle or class change is refused.
        {
            const string vt = "VEHICLES 1 - STANDARD VEHICLES", ct = "VEHICLES 4 - VEHICLE CLASSES";
            var (goneV, addedV) = Diff(T(was, vt), T(now, vt));
            var nowNames = T(now, vt).Select(r => S(r, "VehName")).ToHashSet(StringComparer.Ordinal);
            var goneVehicles = new HashSet<string>(StringComparer.Ordinal);
            // One vehicle turned into another kind: SAP2000's own, or a general one (SdbEdits.StandardVehicles.cs).
            var changedVehicles = new HashSet<string>(StringComparer.Ordinal);
            var wasVehicles = T(was, vt).Concat(T(was, "VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL")).Select(r => S(r, "VehName")).ToHashSet(StringComparer.Ordinal);
            foreach (var r in goneV)
            {
                Handled(vt, r);
                var vn = S(r, "VehName");
                if (nowNames.Contains(vn) || T(now, "VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL").Exists(x => S(x, "VehName") == vn)) { changedVehicles.Add(vn); continue; }
                goneVehicles.Add(vn);
                Do($"delete vehicle {vn}", e => e.DeleteVehicle(vn));
            }
            var newVehicles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in addedV)
            {
                Handled(vt, r);
                var vn = S(r, "VehName"); var type = S(r, "Type"); var scale = r.ContainsKey("ScaleFactor") ? D(r, "ScaleFactor") : 1;
                var old = wasVehicles.Contains(vn);
                if (!old) newVehicles.Add(vn);
                if (!SdbEdits.KeptAsStandard(type, scale)) { No($"vehicle {vn}: {type} at scale {N(scale)} (not one of SAP2000's vehicles the Engine knows the loads of)"); continue; }
                Do($"{(old ? "change" : "add")} vehicle {vn} ({type})", e => { if (type != "HL-93K") e.SetOwnVehicle(vn, type, scale); else if (old) e.MakeStandardVehicle(vn); else e.AddStandardVehicle(vn, type, scale); });
            }
            // General vehicles by their loads (S02 of 2026-12-22, P2).
            {
                static double Or0(Dictionary<string, string> r, string f) => S(r, f).Length > 0 ? D(r, f) : 0;
                const string gt = "VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL", lt = "VEHICLES 3 - GENERAL VEHICLES 2 - LOADS";
                var (hadG, hasG) = (ByKey(was, gt, "VehName"), ByKey(now, gt, "VehName"));
                foreach (var vn in hadG.Keys.Union(hasG.Keys).ToList())
                {
                    List<Dictionary<string, string>> LoadsOf(Dictionary<string, List<Dictionary<string, string>>> t) => T(t, lt).Where(r => S(r, "VehName") == vn).ToList();
                    var (hadL, hasL) = (LoadsOf(was), LoadsOf(now));
                    var isNew = !hadG.ContainsKey(vn);
                    if (nowNames.Contains(vn)) { Handled(gt, hadG[vn]); hadL.ForEach(r => Handled(lt, r)); continue; }
                    if (!isNew && hasG.TryGetValue(vn, out var same) && Row(same) == Row(hadG[vn]) && hadL.Select(Row).SequenceEqual(hasL.Select(Row))) continue;
                    if (!isNew) Handled(gt, hadG[vn]);
                    foreach (var r in hadL.Concat(hasL)) Handled(lt, r);
                    if (!hasG.TryGetValue(vn, out var g)) { goneVehicles.Add(vn); Do($"delete vehicle {vn}", e => e.DeleteVehicle(vn)); continue; }
                    Handled(gt, g);
                    if (isNew && !wasVehicles.Contains(vn)) newVehicles.Add(vn);
                    var loads = hasL.Select(r => new SdbEdits.VehicleLoad(S(r, "LoadType"), Or0(r, "InterUnif"), Or0(r, "InterAxle"), Or0(r, "InterMinD"), Or0(r, "InterMaxD"))).ToList();
                    var stay = S(g, "StayInLane") == "Yes";
                    if (ConvertedFrom(g) is { } own) Do($"{(wasVehicles.Contains(vn) ? "change" : "add")} vehicle {vn} ({own.Type} x {N(own.Scale)}{(own.Allowance == 0 ? "" : $", dynamic allowance {N(own.Allowance)}%")}) as a general vehicle", e => e.SetConvertedVehicle(vn, own.Type, own.Scale, loads, own.Allowance));
                    else Do($"{(wasVehicles.Contains(vn) ? "change" : "add")} general vehicle {vn} ({loads.Count} loads)", e => e.SetGeneralVehicle(vn, loads, stay));
                }
            }
            var (goneC, addedC) = Diff(T(was, ct), T(now, ct));
            var nowClasses = T(now, ct).Select(r => S(r, "VehClass")).ToHashSet(StringComparer.Ordinal);
            var changedClasses = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in goneC)
            {
                Handled(ct, r);
                var cn = S(r, "VehClass");
                if (goneVehicles.Contains(cn) && S(r, "VehName") == cn) continue;
                if (nowClasses.Contains(cn)) changedClasses.Add(cn);
                else if (changedClasses.Add(cn)) Do($"delete vehicle class {cn}", e => e.DeleteVehicleClass(cn));
            }
            var fileClassNames = T(was, ct).Select(r => S(r, "VehClass")).ToHashSet(StringComparer.Ordinal);
            foreach (var r in addedC.Where(r => newVehicles.Contains(S(r, "VehClass")) && S(r, "VehName") == S(r, "VehClass") && D(r, "ScaleFactor") == 1).ToList())
            { Handled(ct, r); addedC.Remove(r); }
            // A new class of one vehicle at scale 1, as the Vehicles 4 - Vehicle Classes import saved it (P17a, 2026-12-16:
            // CPM-CLASS holding CPM-HL). A class of more vehicles, another scale, or a changed class was not in the saves.
            foreach (var cn in addedC.Select(r => S(r, "VehClass")).Concat(changedClasses.Where(nowClasses.Contains)).Distinct(StringComparer.Ordinal).ToList())
            {
                foreach (var x in addedC.Where(r => S(r, "VehClass") == cn)) Handled(ct, x);
                var held = T(now, ct).Where(r => S(r, "VehClass") == cn).Select(r => (S(r, "VehName"), r.ContainsKey("ScaleFactor") ? D(r, "ScaleFactor") : 1.0)).ToList();
                Do($"{(fileClassNames.Contains(cn) ? "change" : "add")} vehicle class {cn} ({string.Join(", ", held.Select(h => h.Item1))})", e => e.SetVehicleClass(cn, held));
            }
        }


        // New materials: SAP2000's own defaults for the type (PropMaterial.SetMaterial), then the Engine's values where
        // they differ from those defaults.
        var wasMaterials = ByKey(was, "MATERIAL PROPERTIES 01 - GENERAL", "Material");
        // One of the file given another type is made as a new one of that type, in the old one's place (single changes test, 2026-12-23).
        bool Retyped(string name, Dictionary<string, string> r) => wasMaterials.TryGetValue(name, out var o) && S(o, "Type") != S(r, "Type");
        foreach (var (name, r) in ByKey(now, "MATERIAL PROPERTIES 01 - GENERAL", "Material").Where(kv => !wasMaterials.ContainsKey(kv.Key) || Retyped(kv.Key, kv.Value)))
        {
            var again = wasMaterials.ContainsKey(name);
            if (again)
                foreach (var tables in new[] { was, now })
                    foreach (var (t, rows) in tables.Where(kv => kv.Key.StartsWith("MATERIAL PROPERTIES", StringComparison.OrdinalIgnoreCase)))
                        foreach (var x in rows.Where(x => S(x, "Material") == name)) Handled(t, x);
            var type = S(r, "Type") switch { "Steel" => 1, "Concrete" => 2, "Other" => 3, "Aluminum" => 4, "ColdFormed" => 5, "Rebar" => 6, "Tendon" => 7, _ => 0 };
            if (type == 0 || S(r, "SymType") is { Length: > 0 } sym && sym != "Isotropic" && sym != "Uniaxial") { No($"material {name} ({S(r, "Type")})"); continue; }
            if (!again) owned.Add(("Material", name));
            var colour = S(r, "Color");
            Dictionary<string, string>? Want(string table) => ByKey(now, table, "Material").GetValueOrDefault(name);
            DoMaterial(again ? $"material {name} changed to {S(r, "Type")}" : $"add material {name} ({S(r, "Type")})", e =>
            {
                if (again) e.SetMaterialAside(name);
                e.AddUserMaterial(name, type, Color(colour));
                var got = CsiTableText.Parse(SdbModel.S2k(e.Model.Section(1), e.Model.File.Program, e.Model.File.Version).Text);
                Dictionary<string, string>? Got(string table) => (got.GetValueOrDefault(table) ?? []).FirstOrDefault(x => S(x, "Material") == name);
                bool Differs(string table, params string[] keys) => Want(table) is { } w && Got(table) is { } g && keys.Any(k => S(w, k) != S(g, k) && !(double.TryParse(S(w, k), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(S(g, k), NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && a == b));
                const string basic = "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES";
                if (type is not (6 or 7) && Differs(basic, "E1", "U12", "A1")) e.SetMaterialIsotropic(name, D(Want(basic)!, "E1"), D(Want(basic)!, "U12"), D(Want(basic)!, "A1"));
                if (type is 6 or 7 && Differs(basic, "E1", "A1")) e.SetMaterialUniaxial(name, D(Want(basic)!, "E1"), D(Want(basic)!, "A1"));
                if (Differs(basic, "UnitWeight")) e.SetMaterialWeightAndMass(name, 1, D(Want(basic)!, "UnitWeight"));
                const string steel = "MATERIAL PROPERTIES 03A - STEEL DATA", concrete = "MATERIAL PROPERTIES 03B - CONCRETE DATA", rebar = "MATERIAL PROPERTIES 03E - REBAR DATA", tendon = "MATERIAL PROPERTIES 03F - TENDON DATA",
                    aluminum = "MATERIAL PROPERTIES 03C - ALUMINUM DATA", cold = "MATERIAL PROPERTIES 03D - COLD FORMED DATA";
                if (type == 1 && Differs(steel, "Fy", "Fu", "EffFy", "EffFu")) { var w = Want(steel)!; e.SetSteelStrengths(name, D(w, "Fy"), D(w, "Fu"), D(w, "EffFy"), D(w, "EffFu")); }
                if (type == 2 && Differs(concrete, "Fc")) e.SetConcreteStrength(name, D(Want(concrete)!, "Fc"));
                if (type == 6 && Differs(rebar, "Fy", "Fu", "EffFy", "EffFu")) { var w = Want(rebar)!; e.SetRebarStrengths(name, D(w, "Fy"), D(w, "Fu"), D(w, "EffFy"), D(w, "EffFu")); }
                if (type == 7 && Differs(tendon, "Fy", "Fu")) { var w = Want(tendon)!; e.SetTendonStrengths(name, D(w, "Fy"), D(w, "Fu")); }
                if (type == 4 && Want(aluminum) is { } al)
                {
                    e.SetAluminumStrengths(name, D(al, "Fcy"), D(al, "Fty"), D(al, "Ftu"), D(al, "Fsu"));
                    e.SetAluminumAlloy(name, S(al, "AlumType"), S(al, "Alloy"));
                }
                if (type == 5 && Want(cold) is { } cf) e.SetColdFormedStrengths(name, D(cf, "Fy"), D(cf, "Fu"));
                if (S(r, "Grade").Length > 0) e.SetMaterialGrade(name, S(r, "Grade"));
                if (Yes(r, "TempDepend")) e.SetMaterialTemperatures(name, AtTemperatures(name));
                // The rest the Engine gives, over SAP2000's defaults: strain hardening, damping, acceptance strains, notes (CPM-S355
                // of the every-command run lost them on P01, 2026-12-23).
                else FillNew(e, now, name, "Material", t => t.StartsWith("MATERIAL PROPERTIES 0", StringComparison.OrdinalIgnoreCase), k => k is not ("Material" or "Type" or "TempDepend" or "Color" or "GUID"));
                if (again) e.PutMaterialInPlace(name);
            });
        }
        // A material of the file given another grade or other strengths. The coupled model's yield stress is the same number shown
        // again, so the strengths go in by their own step and not field by field.
        foreach (var (name, r) in ByKey(now, "MATERIAL PROPERTIES 01 - GENERAL", "Material").Where(kv => wasMaterials.ContainsKey(kv.Key)))
        {
            var had = wasMaterials[name];
            if (Retyped(name, r)) continue;
            if (Yes(r, "TempDepend") || Yes(had, "TempDepend")) continue;
            const string generalOf = "MATERIAL PROPERTIES 01 - GENERAL", coupledOf = "MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA";
            if (S(had, "Grade") != S(r, "Grade") && S(had, "Type") == S(r, "Type"))
            {
                var grade = S(r, "Grade");
                DoMaterial($"material {name}'s grade: {(grade.Length > 0 ? grade : "none")}", e => e.SetMaterialGrade(name, grade));
                var same = new Dictionary<string, string>(had, StringComparer.OrdinalIgnoreCase);
                if (grade.Length > 0) same["Grade"] = grade; else same.Remove("Grade");
                Handled(generalOf, had); Handled(generalOf, r);
                if (Row(same) != Row(r)) Change(generalOf, same, r, $"material {name}");
            }
            // An isotropic material's E, U and A, as PropMaterial.SetMPIsotropic changed one (n001, n010): its shear modulus is worked out from
            // them and has no place of its own, so the row changed field by field was refused for it (single changes test, 2026-12-23).
            const string basicOf = "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES";
            if (S(r, "SymType").Equals("Isotropic", StringComparison.OrdinalIgnoreCase) && S(had, "SymType").Equals("Isotropic", StringComparison.OrdinalIgnoreCase) && S(had, "Type") == S(r, "Type")
                && ByKey(was, basicOf, "Material").GetValueOrDefault(name) is { } was2 && ByKey(now, basicOf, "Material").GetValueOrDefault(name) is { } now2
                && S(now2, "E1").Length > 0 && S(now2, "U12").Length > 0 && S(now2, "A1").Length > 0 && (Value(S(was2, "E1")) != Value(S(now2, "E1")) || Value(S(was2, "U12")) != Value(S(now2, "U12"))))
            {
                DoMaterial($"material {name}: E {S(now2, "E1")}, U {S(now2, "U12")}, A {S(now2, "A1")}", e => e.SetMaterialIsotropic(name, D(now2, "E1"), D(now2, "U12"), D(now2, "A1")));
                var same = new Dictionary<string, string>(was2, StringComparer.OrdinalIgnoreCase);
                foreach (var k in new[] { "E1", "U12", "A1", "G12" }) if (now2.TryGetValue(k, out var v)) same[k] = v;
                Handled(basicOf, was2); Handled(basicOf, now2);
                if (Row(same) != Row(now2)) Change(basicOf, same, now2, $"material {name}");
            }
            foreach (var (table, keys) in new (string, string[])[] { ("MATERIAL PROPERTIES 03A - STEEL DATA", ["Fy", "Fu", "EffFy", "EffFu"]), ("MATERIAL PROPERTIES 03E - REBAR DATA", ["Fy", "Fu", "EffFy", "EffFu"]), ("MATERIAL PROPERTIES 03F - TENDON DATA", ["Fy", "Fu"]),
                ("MATERIAL PROPERTIES 03C - ALUMINUM DATA", ["Fcy", "Fty", "Ftu", "Fsu"]), ("MATERIAL PROPERTIES 03D - COLD FORMED DATA", ["Fy", "Fu"]) })
            {
                if (ByKey(was, table, "Material").GetValueOrDefault(name) is not { } o || ByKey(now, table, "Material").GetValueOrDefault(name) is not { } n || keys.Any(k => S(n, k).Length == 0) || keys.All(k => Value(S(o, k)) == Value(S(n, k)))) continue;
                var v = keys.Select(k => D(n, k)).ToArray();
                DoMaterial($"material {name}: {string.Join(", ", keys.Select(k => $"{k} {S(n, k)}"))}", e =>
                {
                    if (table.Contains("STEEL")) e.SetSteelStrengths(name, v[0], v[1], v[2], v[3]);
                    else if (table.Contains("ALUMINUM")) e.SetAluminumStrengths(name, v[0], v[1], v[2], v[3]);
                    else if (table.Contains("COLD FORMED")) e.SetColdFormedStrengths(name, v[0], v[1]);
                    else if (table.Contains("REBAR")) e.SetRebarStrengths(name, v[0], v[1], v[2], v[3]);
                    else e.SetTendonStrengths(name, v[0], v[1]);
                });
                var same = new Dictionary<string, string>(o, StringComparer.OrdinalIgnoreCase);
                foreach (var k in keys) same[k] = S(n, k);
                Handled(table, o); Handled(table, n);
                if (Row(same) != Row(n)) Change(table, same, n, $"material {name}");
                if (ByKey(was, coupledOf, "Material").GetValueOrDefault(name) is { } co && ByKey(now, coupledOf, "Material").GetValueOrDefault(name) is { } cn)
                {
                    var stressed = new Dictionary<string, string>(co, StringComparer.OrdinalIgnoreCase) { ["YieldStress"] = S(cn, "YieldStress") };
                    if (Row(stressed) == Row(cn)) { Handled(coupledOf, co); Handled(coupledOf, cn); }
                }
            }
        }
        // A material's values at each temperature of table 01T, from its rows with that Temp in tables 02 and 03 (P4 CPM-TD, DB, 2026-12-23).
        List<(double Temperature, IReadOnlyDictionary<string, string> Values)> AtTemperatures(string name)
        {
            var list = new List<(double, IReadOnlyDictionary<string, string>)>();
            foreach (var t in T(now, "MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES").Where(x => S(x, "Material") == name).Select(x => D(x, "Temp")).Distinct().Order())
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in now.Where(kv => kv.Key.StartsWith("MATERIAL PROPERTIES 02", StringComparison.OrdinalIgnoreCase) || kv.Key.StartsWith("MATERIAL PROPERTIES 03", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(kv => kv.Value).Where(x => S(x, "Material") == name && S(x, "Temp").Length > 0 && D(x, "Temp") == t))
                    foreach (var (k, v) in row) values.TryAdd(k, v);
                list.Add((t, values));
            }
            return list;
        }
        // A material of the file made temperature dependent, given other temperatures or other values at them, or made plain again.
        foreach (var (name, r) in ByKey(now, "MATERIAL PROPERTIES 01 - GENERAL", "Material").Where(kv => wasMaterials.ContainsKey(kv.Key)))
        {
            var old = wasMaterials[name];
            if (Retyped(name, r)) continue;
            if (!Yes(r, "TempDepend") && !Yes(old, "TempDepend")) continue;
            var both = new[] { was, now }.Select(t => t.Where(kv => kv.Key.StartsWith("MATERIAL PROPERTIES 0", StringComparison.OrdinalIgnoreCase) && !kv.Key.StartsWith("MATERIAL PROPERTIES 01 -", StringComparison.OrdinalIgnoreCase))
                .SelectMany(kv => kv.Value.Where(x => S(x, "Material") == name).Select(x => (Table: kv.Key, Row: x))).ToList()).ToList();
            if (S(old, "TempDepend") == S(r, "TempDepend") && both[0].Select(x => x.Table + Row(x.Row)).SequenceEqual(both[1].Select(x => x.Table + Row(x.Row)))) continue;
            foreach (var x in both.SelectMany(b => b)) Handled(x.Table, x.Row);
            var plain = new Dictionary<string, string>(old, StringComparer.OrdinalIgnoreCase) { ["TempDepend"] = S(r, "TempDepend") };
            Handled("MATERIAL PROPERTIES 01 - GENERAL", old);
            if (Row(plain) == Row(r)) Handled("MATERIAL PROPERTIES 01 - GENERAL", r);
            else Change("MATERIAL PROPERTIES 01 - GENERAL", plain, r, $"material {name}");
            var temps = Yes(r, "TempDepend") ? AtTemperatures(name) : [];
            if (Yes(r, "TempDepend") && temps.Count == 0) { No($"material {name}, temperature dependent with no temperatures"); continue; }
            // Made plain, it has the one set of values the Engine gives it.
            var own = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in both[1].Where(x => x.Table.StartsWith("MATERIAL PROPERTIES 02", StringComparison.OrdinalIgnoreCase) || x.Table.StartsWith("MATERIAL PROPERTIES 03", StringComparison.OrdinalIgnoreCase)))
                foreach (var (k, v) in x.Row) own.TryAdd(k, v);
            DoMaterial(temps.Count == 0 ? $"material {name}: not temperature dependent" : $"material {name} at {string.Join(", ", temps.Select(t => N(t.Temperature)))} degrees", e => e.SetMaterialTemperatures(name, temps, own));
        }

        // Load cases: a new modal case, other loads in a linear static case, a deleted case.
        var wasCases = ByKey(was, "LOAD CASE DEFINITIONS", "Case");
        var nowCases = ByKey(now, "LOAD CASE DEFINITIONS", "Case");
        foreach (var (name, r) in ByKey(now, "CASE - MODAL 1 - GENERAL", "Case").Where(kv => !wasCases.ContainsKey(kv.Key)))
        {
            var like = ByKey(was, "CASE - MODAL 1 - GENERAL", "Case").Values.OrderBy(o => S(o, "ModeType") == S(r, "ModeType") ? 0 : 1).FirstOrDefault();
            // The first Ritz case of a file is a copy of an eigen one with the kind changed (W9: RITZ-ST beside MOD-ST).
            var ritz = S(r, "ModeType").Equals("Ritz", StringComparison.OrdinalIgnoreCase);
            if (like is null) { No($"modal case {name}"); continue; }
            owned.Add(("Case", name));
            var from = S(like, "Case"); var (max, min) = ((int)D(r, "MaxNumModes"), (int)D(r, "MinNumModes"));
            Do($"add modal case {name} ({max} modes) like {from}", e => e.AddModalCase(name, from, max, min, ritz));
            // The copy takes the like case's run flag; the Engine's own goes in after (button test on the pile: RunCase No).
            if (nowCases.TryGetValue(name, out var def) && S(def, "RunCase") is { Length: > 0 } run && wasCases.TryGetValue(from, out var likeDef) && S(likeDef, "RunCase") != run)
                Do($"modal case {name}: run {run}", e => e.SetField("LOAD CASE DEFINITIONS", e.FindRow("LOAD CASE DEFINITIONS", "Case", name), "RunCase", run));
        }
        // A new hyperstatic case (AddHyperstaticCase, P17a CPM-HYP). What that save did not show stays refused by name.
        foreach (var (name, r) in nowCases.Where(kv => !wasCases.ContainsKey(kv.Key) && S(kv.Value, "Type").Equals("Hyperstatic", StringComparison.OrdinalIgnoreCase)))
        {
            NonlinearRows(now, name).ForEach(x => Handled(x.Table, x.Row));
            owned.Add(("Case", name));
            var baseCase = S(r, "BaseCase");
            var scale = S(r, "Scale") is { Length: > 0 } sf ? D(r, "Scale") : 1;
            if (scale != 1) { No($"hyperstatic case {name} with scale {N(scale)} (SAP2000's hyperstatic case has no scale factor)"); continue; }
            if (baseCase.Length == 0) { Do($"add hyperstatic case {name} with no base case", e => e.AddHyperstaticCase(name, null)); continue; }
            if (!nowCases.TryGetValue(baseCase, out var b) || S(b, "Type") != "LinStatic") { No($"hyperstatic case {name} on {baseCase}: SAP2000 26.3 itself takes only a linear static base case, and refused a nonlinear one (C1m, 2026-12-23)"); continue; }
            Do($"add hyperstatic case {name} on {baseCase}", e => e.AddHyperstaticCase(name, baseCase));
        }
        // History, response spectrum and buckling cases, new or changed (SdbSave.CaseSettings.cs).
        CaseRows(was, now, Handled, name => owned.Add(("Case", name)), Do, No);
        foreach (var name in wasCases.Keys.Where(n => !nowCases.ContainsKey(n))) { owned.Add(("Case", name)); owned.Add(("LCName", name)); Delete($"delete load case {name}", e => e.DeleteLoadCase(name)); }
        // A soil profile goes after the cases that stand on it, and a material after the profiles of it.
        foreach (var name in goneSoils) Delete($"delete soil profile {name}", e => e.DeleteSoilProfile(name));
        foreach (var name in wasMaterials.Keys.Where(n => !ByKey(now, "MATERIAL PROPERTIES 01 - GENERAL", "Material").ContainsKey(n))) { owned.Add(("Material", name)); Delete($"delete material {name}", e => e.DeleteMaterial(name)); }
        foreach (var name in deletedPatterns) Delete($"delete load pattern {name}", e => e.DeleteLoadPattern(name));
        // A new moving load case (define_moving_case): SdbEdits.AddMovingCase, as P17c, P17e and P17f saved one assignment
        // and P23b-d more (SAP2000 26.3, 2026-12-16/17). SAP2000 gives it a MultiLane factor of 1 for each lane of the
        // model; other factors were in no save. A moving case whose assignments change: SdbEdits.SetMovingAssignments (P23c, P23d).
        List<SdbEdits.MovingAssignment>? Assignments(string name, List<Dictionary<string, string>> assigns, List<Dictionary<string, string>> lanes)
        {
            var list = new List<SdbEdits.MovingAssignment>();
            foreach (var a in assigns.OrderBy(x => D(x, "AssignNum")))
            {
                var num = S(a, "AssignNum");
                var laneNames = lanes.Where(x => S(x, "AssignNum") == num || assigns.Count == 1 && S(x, "AssignNum") == "").Select(x => S(x, "Lane")).Where(x => x.Length > 0).ToList();
                // A new model from a file has the case and no lanes, which SAP2000 26.3 saves so (13-new, 2026-12-31): 1 lane loaded at most, of none.
                if (laneNames.Count == 0) { list.Add(new(S(a, "VehClass"), D(a, "ScaleFactor"), (int)D(a, "MinLoaded"), 1, laneNames)); continue; }
                var min = (int)D(a, "MinLoaded");
                var max = S(a, "MaxLoaded") is { Length: > 0 } ? (int)D(a, "MaxLoaded") : laneNames.Count;
                if (max == 0) max = laneNames.Count;
                list.Add(new(S(a, "VehClass"), D(a, "ScaleFactor"), min, max, laneNames));
            }
            return list.Count == 0 ? null : list;
        }
        static List<double> MultiLane(List<Dictionary<string, string>> rows)
        {
            // By the number of lanes loaded; one with no row is SAP2000's 1.
            var by = rows.Where(x => D(x, "NumberLanes") >= 1).GroupBy(x => (int)D(x, "NumberLanes")).ToDictionary(g => g.Key, g => D(g.Last(), "ScaleFactor"));
            return by.Count == 0 ? [] : [.. Enumerable.Range(1, by.Keys.Max()).Select(k => by.GetValueOrDefault(k, 1))];
        }
        static bool SameRows(List<Dictionary<string, string>> a, List<Dictionary<string, string>> b)
        {
            static string Key(Dictionary<string, string> r) => string.Join("|", r.Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key + "=" + (double.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d.ToString("R", CultureInfo.InvariantCulture) : kv.Value)));
            return a.Select(Key).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(b.Select(Key).OrderBy(x => x, StringComparer.Ordinal));
        }
        string Says(List<SdbEdits.MovingAssignment> list) => string.Join("; ", list.Select(a => $"class {a.Class} x {N(a.Scale)} on {string.Join(", ", a.Lanes)}, {a.MinLoaded} to {a.MaxLoaded} lanes loaded"));
        foreach (var (name, r) in nowCases.Where(kv => S(kv.Value, "Type").Equals("LinMoving", StringComparison.OrdinalIgnoreCase)))
        {
            var assigns = T(now, "CASE - MOVING LOAD 1 - LANE ASSIGNMENTS").Where(x => S(x, "Case") == name).ToList();
            var lanes = T(now, "CASE - MOVING LOAD 2 - LANES LOADED").Where(x => S(x, "Case") == name).ToList();
            var factors = T(now, "CASE - MOVING LOAD 3 - MULTILANE FACTORS").Where(x => S(x, "Case") == name).ToList();
            if (wasCases.ContainsKey(name))
            {
                var wasAssigns = T(was, "CASE - MOVING LOAD 1 - LANE ASSIGNMENTS").Where(x => S(x, "Case") == name).ToList();
                var wasLoaded = T(was, "CASE - MOVING LOAD 2 - LANES LOADED").Where(x => S(x, "Case") == name).ToList();
                var wasFactors = T(was, "CASE - MOVING LOAD 3 - MULTILANE FACTORS").Where(x => S(x, "Case") == name).ToList();
                // A lane added gives the case its last factor, 1, by itself, unless the case has factors of its own to number again (C1n).
                static bool Ones(List<Dictionary<string, string>> rows) => rows.All(x => D(x, "ScaleFactor") == 1);
                // Every lane deleted: its factor goes with it (DeleteLane), so none are left, as in SAP2000's own new model from a file (13-new, 2026-12-31).
                if (factors.Count == 0 && T(now, "LANE DEFINITION DATA").Count == 0) wasFactors.ForEach(x => Handled("CASE - MOVING LOAD 3 - MULTILANE FACTORS", x));
                if (factors.Count > wasFactors.Count && Ones(factors) && Ones(wasFactors)) factors.ForEach(x => Handled("CASE - MOVING LOAD 3 - MULTILANE FACTORS", x));
                else if (factors.Count > 0 && !SameRows(wasFactors, factors))
                {
                    wasFactors.Concat(factors).ToList().ForEach(x => Handled("CASE - MOVING LOAD 3 - MULTILANE FACTORS", x));
                    var multi = MultiLane(factors);
                    Do($"moving load case {name}: MultiLane scale factors {string.Join(", ", multi.Select(N))}", e => e.SetMultiLaneFactors(name, multi));
                }
                if (SameRows(wasAssigns, assigns) && SameRows(wasLoaded, lanes)) continue;
                wasAssigns.ForEach(x => Handled("CASE - MOVING LOAD 1 - LANE ASSIGNMENTS", x));
                wasLoaded.ForEach(x => Handled("CASE - MOVING LOAD 2 - LANES LOADED", x));
                assigns.ForEach(x => Handled("CASE - MOVING LOAD 1 - LANE ASSIGNMENTS", x));
                lanes.ForEach(x => Handled("CASE - MOVING LOAD 2 - LANES LOADED", x));
                if (Assignments(name, assigns, lanes) is not { } changed) { No($"moving load case {name} with an assignment of no lanes"); continue; }
                Do($"moving load case {name} assignments: {Says(changed)}", e => e.SetMovingAssignments(name, changed));
                continue;
            }
            Handled("LOAD CASE DEFINITIONS", r);
            assigns.ForEach(x => Handled("CASE - MOVING LOAD 1 - LANE ASSIGNMENTS", x));
            lanes.ForEach(x => Handled("CASE - MOVING LOAD 2 - LANES LOADED", x));
            factors.ForEach(x => Handled("CASE - MOVING LOAD 3 - MULTILANE FACTORS", x));
            var list = Assignments(name, assigns, lanes);
            // Its design type, when the engineer chose one, and the case it starts from go in further down, as any new case's.
            if (list is null) { No($"moving load case {name} with {(assigns.Count == 0 ? "no lane assignment" : "an assignment of no lanes")}"); continue; }
            owned.Add(("Case", name));
            Do($"add moving load case {name}: {Says(list)}", e => e.AddMovingCase(name, list, factors.Any(x => D(x, "ScaleFactor") != 1) ? MultiLane(factors) : null));
        }
        // A new nonlinear static case with P-Delta (Convert Combos to Nonlinear Cases, define_load_case): SdbEdits.
        // AddNonlinearStaticCase, from zero, its other nonlinear parameters SAP2000's defaults (sap-kinds-am N01). A case
        // a converted combination holds is written with the combination above (sap-kind-cd N02, N03).
        foreach (var (name, r) in nowCases.Where(kv => !wasCases.ContainsKey(kv.Key) && S(kv.Value, "Type") == "NonStatic" && !owned.Contains(("Case", kv.Key))))
        {
            var rows = T(now, "CASE - STATIC 1 - LOAD ASSIGNMENTS").Where(x => S(x, "Case") == name).ToList();
            var geometric = T(now, "CASE - STATIC 4 - NONLINEAR PARAMETERS").Where(x => S(x, "Case") == name).Select(x => S(x, "GeoNonLin")).FirstOrDefault() ?? "None";
            Handled("LOAD CASE DEFINITIONS", r);
            // Geometric nonlinearity none, P-Delta or P-Delta plus large displacements (P15f: CPM-NL0, CPM-NLG2), and the settings of
            // W5 and W10. Where it starts from: CaseStarts.
            var geoKnown = geometric.ToUpperInvariant() is "NONE" or "P-DELTA" or "LARGE DISPL" or "P-DELTA AND LARGE DISPLACEMENTS" or "P-DELTA PLUS LARGE DISPLACEMENTS";
            if (rows.Count == 0 || rows.Any(x => S(x, "LoadType") != "Load pattern") || !geoKnown)
            { No($"nonlinear static case {name} ({Row(r)}, geometric nonlinearity {geometric})"); continue; }
            var settings = NonlinearRows(now, name).Where(x => CaseSettingTables.Contains(x.Table)).SelectMany(x => x.Row.Where(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID" or "GeoNonLin")).Select(kv => (x.Table, Field: kv.Key, kv.Value))).ToList();
            if (settings.Find(x => !SdbEdits.CaseFields.Any(f => f.Types.Contains(2) && f.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && f.Field == x.Field) && x.Field != "SolScheme") is { Field: not null } odd)
            { No($"nonlinear static case {name} with {odd.Field} {odd.Value} (no SAP2000 26.3 save has it)"); continue; }
            // Its additional controlled displacements were passed over without a word (2026-12-23).
            if (T(now, SdbEdits.StaticCase + "7 - ADDITIONAL CONTROLLED DISPLACEMENTS").Exists(x => S(x, "Case") == name)) { No($"nonlinear static case {name} with additional controlled displacements (no SAP2000 26.3 save has them)"); continue; }
            rows.ForEach(x => Handled("CASE - STATIC 1 - LOAD ASSIGNMENTS", x));
            owned.Add(("Case", name));
            var loads = rows.Select(x => (S(x, "LoadName"), D(x, "LoadSF"))).ToList();
            Do($"add nonlinear static case {name} with geometric nonlinearity {geometric}{(settings.Count == 0 ? "" : ", " + string.Join(", ", settings.Select(x => $"{x.Field} {x.Value}")))}: {string.Join(", ", loads.Select(l => N(l.Item2) + " " + l.Item1))}",
                e =>
                {
                    e.AddNonlinearStaticCase(name, loads, geometric);
                    if (settings.Count > 0) e.SetCaseSettings(name, settings);
                    if (S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField("LOAD CASE DEFINITIONS", e.FindRow("LOAD CASE DEFINITIONS", "Case", name), "RunCase", "No");
                });
        }
        CaseStarts(wasCases, nowCases, Do, No);
        // A new case's own design type and bridge design action (Design..., the case form of 2026-12-22; sap-vars v060, v061, w004).
        foreach (var (name, r) in nowCases.Where(kv => !wasCases.ContainsKey(kv.Key)))
        {
            var chosen = new[] { ("DesTypeOpt", "DesignType"), ("DesActOpt", "DesignAct") }.Where(p => S(r, p.Item1).StartsWith("User", StringComparison.OrdinalIgnoreCase)).SelectMany(p => new[] { (Field: p.Item1, Value: S(r, p.Item1)), (Field: p.Item2, Value: S(r, p.Item2)) }).ToList();
            if (chosen.Count == 0) continue;
            Do($"load case {name}: {string.Join(", ", chosen.Select(x => $"{x.Field} {x.Value}"))}", e =>
            {
                var at = e.FindRow("LOAD CASE DEFINITIONS", "Case", name);
                foreach (var (field, value) in chosen) e.SetField("LOAD CASE DEFINITIONS", at, field, value);
            });
        }
        if (genChanged)
        {
            var names = genNow.SelectMany(g => g).Select(x => S(x, "GenDispl")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Do(names.Count == 0 ? "no generalized displacements" : $"generalized displacements: {string.Join(", ", names)}", e => e.SetGeneralizedDisplacements(genNow[0], genNow[1]));
        }
        // The cases in the automatic design combinations, of any design: put in, or taken out (a deleted case goes with its case).
        const string limitStates = "AUTO COMBINATION OPTION DATA 02 - USER DATA";
        {
            static (long Design, int Kind, string Name) State(Dictionary<string, string> r) =>
                (SdbEdits.DesignNumber(S(r, "DesignType")), S(r, "LSType").ToUpperInvariant() switch { "STRENGTH" => 1, "DEFLECTION" => 2, _ => 0 }, S(r, "LCName"));
            var (had, has) = (T(was, limitStates).Select(State).ToHashSet(), T(now, limitStates).Select(State).ToHashSet());
            foreach (var r in T(now, limitStates).Where(r => !had.Contains(State(r))))
            {
                var (design, kind, name) = State(r);
                Handled(limitStates, r);
                if (design == 0 || kind == 0 || !nowCases.ContainsKey(name)) No($"load case {name} in the automatic combinations ({Row(r)})");
                else Do($"load case {name} in the automatic {S(r, "DesignType")} {S(r, "LSType")} combinations", e => e.UseInLimitState(name, design, kind));
            }
            // A model with none of these rows and no general one says nothing of them, so nothing is taken out (C1r has the general one alone).
            if (has.Count > 0 || T(now, "AUTO COMBINATION OPTION DATA 01 - GENERAL").Count > 0)
                foreach (var r in T(was, limitStates).Where(r => !has.Contains(State(r)) && nowCases.ContainsKey(S(r, "LCName")) && State(r) is { Design: > 0, Kind: > 0 }))
                {
                    var (design, kind, name) = State(r);
                    Handled(limitStates, r);
                    Do($"load case {name} out of the automatic {S(r, "DesignType")} {S(r, "LSType")} combinations", e => e.UseInLimitState(name, design, kind, false));
                }
        }
        {
            var a = T(was, "CASE - STATIC 1 - LOAD ASSIGNMENTS").GroupBy(r => S(r, "Case")).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var g in T(now, "CASE - STATIC 1 - LOAD ASSIGNMENTS").GroupBy(r => S(r, "Case")))
            {
                if (!a.TryGetValue(g.Key, out var old) || owned.Contains(("Case", g.Key))) continue;
                foreach (var r in old.Concat(g)) Handled("CASE - STATIC 1 - LOAD ASSIGNMENTS", r);
                if (string.Join("\n", old.Select(Row)) == string.Join("\n", g.Select(Row))) continue;
                if (g.Any(r => S(r, "LoadType") != "Load pattern")) { No($"loads of case {g.Key}"); continue; }
                var loads = g.Select(r => (S(r, "LoadName"), D(r, "LoadSF"))).ToList(); var c = g.Key;
                Do($"case {c}: loads {string.Join(", ", loads.Select(l => N(l.Item2) + " " + l.Item1))}", e => e.SetCaseLoads(c, loads));
            }
        }

        // Grid lines (Define > Coordinate Systems/Grids): new and deleted lines of a system the file has.
        {
            static string Key(Dictionary<string, string> r) => S(r, "CoordSys") + "|" + S(r, "AxisDir") + "|" + Value(S(r, S(r, "AxisDir") == "T" ? "TAngle" : "XRYZCoord")) + "|" + S(r, "GridID");
            var a = T(was, "GRID LINES").Where(r => !newSystems.Contains(S(r, "CoordSys"))).GroupBy(Key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var b = T(now, "GRID LINES").Where(r => !newSystems.Contains(S(r, "CoordSys"))).GroupBy(Key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            // A system's bubble size and all-visible flag ride on its first line: compared without them.
            static string Line(Dictionary<string, string> r) => Row(r.Where(kv => kv.Key is not ("BubbleSize" or "AllVisible")).ToDictionary(kv => kv.Key, kv => kv.Value));
            // A cylindrical GLOBAL (SAP2000's Solid Models arches, 2027-01-02): its lines, plan lines and elevations are made again when
            // any of them, or its kind, is another.
            if (new[] { a, b }.Any(t => t.Values.Any(DefineTables.IsGlobalRound)))
            {
                var (had, has) = (a.Where(kv => S(kv.Value, "CoordSys") == "GLOBAL").ToList(), b.Where(kv => S(kv.Value, "CoordSys") == "GLOBAL").ToList());
                var alike = had.Count == has.Count && has.All(kv => a.TryGetValue(kv.Key, out var o) && Line(o) == Line(kv.Value));
                foreach (var t in new[] { was, now }) foreach (var r in T(t, "COORDINATE SYSTEMS").Where(r => S(r, "Name") == "GLOBAL")) Handled("COORDINATE SYSTEMS", r);
                if (!alike)
                {
                    foreach (var (k, r) in had) { a.Remove(k); Handled("GRID LINES", r); }
                    foreach (var (k, r) in has) { b.Remove(k); Handled("GRID LINES", r); }
                    var round = has.Exists(kv => DefineTables.IsGlobalRound(kv.Value));
                    var lines = has.Select(kv => kv.Value).Select(r => new SdbEdits.SystemLine(S(r, "AxisDir") switch { "X" or "R" => 0, "Y" or "T" => 1, _ => 2 }, S(r, "GridID"), D(r, S(r, "AxisDir") == "T" ? "TAngle" : "XRYZCoord"), S(r, "LineType") is "" or "Primary",
                        Color(S(r, "LineColor") is { Length: > 0 } c ? c : "Gray8Dark"), S(r, "Visible") != "No", S(r, "BubbleLoc") == "Start")).ToList();
                    var size = has.Select(kv => S(kv.Value, "BubbleSize")).FirstOrDefault(v => v.Length > 0);
                    Do($"the {lines.Count} grid lines of GLOBAL, {(round ? "cylindrical" : "Cartesian")}", e => { if (size is not null) e.SetGridBubbleSize("GLOBAL", double.Parse(size, CultureInfo.InvariantCulture)); e.GlobalGridLines(lines, round); });
                }
            }
            // A Z line at a new level, the rest of it the same (Define Stories in the Engine moves a story's level; SAP2000's
            // Grids form with Glue to Grid Lines off, sap-kind-fg F03): moved, not deleted and added.
            static string Moved(Dictionary<string, string> r) => Line(r.Where(kv => kv.Key != "XRYZCoord").ToDictionary(kv => kv.Key, kv => kv.Value));
            var goneZ = a.Where(kv => !b.ContainsKey(kv.Key) && S(kv.Value, "AxisDir").Equals("Z", StringComparison.OrdinalIgnoreCase)).ToList();
            var newZ = b.Where(kv => !a.ContainsKey(kv.Key) && S(kv.Value, "AxisDir").Equals("Z", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var alike in goneZ.GroupBy(o => Moved(o.Value)).ToList())
            {
                // Lines that are the same but for their height (Model-B's have no labels) go in order, when as many come as go.
                var from = alike.OrderBy(o => D(o.Value, "XRYZCoord")).ToList();
                var to = newZ.Where(n => Moved(n.Value) == alike.Key).OrderBy(n => D(n.Value, "XRYZCoord")).ToList();
                if (from.Count != to.Count) continue;
                var moves = from.Zip(to, (f, n) => (Cs: S(f.Value, "CoordSys"), Id: S(f.Value, "GridID"), From: D(f.Value, "XRYZCoord"), To: D(n.Value, "XRYZCoord"))).ToList();
                foreach (var f in from) { a.Remove(f.Key); Handled("GRID LINES", f.Value); }
                foreach (var n in to) { b.Remove(n.Key); newZ.Remove(n); Handled("GRID LINES", n.Value); }
                // Down from the lowest and up from the highest, so none lands on one still to go.
                foreach (var (cs, id, at, level) in moves.Where(x => x.To < x.From).Concat(moves.Where(x => x.To > x.From).Reverse()))
                    Do($"move grid line {id} Z {N(at)} to {N(level)} in {cs}", e => e.MoveZGridLine(cs, id, at, level));
            }
            // The first lines of the global system in a file made with none (SF1 and SF1-link, 2026-12-23).
            if (!a.Values.Any(r => S(r, "CoordSys") == "GLOBAL") && b.Values.Where(r => S(r, "CoordSys") == "GLOBAL").ToList() is { Count: > 0 } first && first.All(r => S(r, "AxisDir") is "X" or "Y" or "Z"))
            {
                foreach (var r in first) { Handled("GRID LINES", r); b.Remove(Key(r)); }
                var lines = first.Select(r => new SdbEdits.SystemLine(S(r, "AxisDir") switch { "X" => 0, "Y" => 1, _ => 2 }, S(r, "GridID"), D(r, "XRYZCoord"), S(r, "LineType") is "" or "Primary",
                    Color(S(r, "LineColor") is { Length: > 0 } c ? c : "Gray8Dark"), S(r, "Visible") != "No", S(r, "BubbleLoc") == "Start")).ToList();
                var size = first.Select(r => S(r, "BubbleSize")).FirstOrDefault(v => v.Length > 0);
                Do($"the first {lines.Count} grid lines of GLOBAL", e => { if (size is not null) e.SetGridBubbleSize("GLOBAL", double.Parse(size, CultureInfo.InvariantCulture)); e.FirstGridLines("GLOBAL", lines); });
            }
            // A line at the same place with another label or looks: changed where it is, not deleted and added (a new model started from a
            // file whose lines have no labels, SF1-link and SF1-pipe, 2026-12-23).
            static string Place(Dictionary<string, string> r) => Key(r)[..(Key(r).Length - S(r, "GridID").Length)];
            foreach (var (gk, g) in a.Where(kv => S(kv.Value, "AxisDir") is "X" or "Y" or "Z").ToList())
            {
                if (b.TryGetValue(gk, out var same) && Line(same) == Line(g) || a.Values.Count(o => Place(o) == Place(g)) != 1 || b.Where(n => Place(n.Value) == Place(g)).ToList() is not [var only]) continue;
                a.Remove(gk); b.Remove(only.Key);
                Handled("GRID LINES", g); Handled("GRID LINES", only.Value);
                var (n, cs, axis, from, at) = (only.Value, S(g, "CoordSys"), S(g, "AxisDir"), S(g, "GridID"), D(g, "XRYZCoord"));
                Do($"grid line {axis} {N(at)} in {cs}: {from} -> {S(n, "GridID")}", e => e.ChangeGridLine(cs, axis, from, at, S(n, "GridID"), S(n, "LineType") is "" or "Primary", Color(S(n, "LineColor") is { Length: > 0 } c ? c : "Gray8Dark"), S(n, "Visible") != "No", S(n, "BubbleLoc") == "Start"));
            }
            foreach (var (key, r) in b)
            {
                if (a.TryGetValue(key, out var old)) { if (Line(old) == Line(r)) { Handled("GRID LINES", r); Handled("GRID LINES", old); } continue; }
                Handled("GRID LINES", r);
                var (cs, axis, id, at) = (S(r, "CoordSys"), S(r, "AxisDir"), S(r, "GridID"), D(r, S(r, "AxisDir") == "T" ? "TAngle" : "XRYZCoord"));
                var (type, colour, visible, bubble) = (S(r, "LineType"), S(r, "LineColor"), S(r, "Visible"), S(r, "BubbleLoc"));
                Do($"add grid line {id} {axis} {N(at)} in {cs}", e => e.AddGridLine(cs, axis, id, at, type.Length == 0 || type == "Primary", Color(colour.Length == 0 ? "Gray8Dark" : colour), !visible.Equals("No", StringComparison.OrdinalIgnoreCase), bubble.Length == 0 ? null : bubble == "Start"));
            }
            // A system's first line carries its bubble size: the rows with a line before them differ only there.
            // A line gone from the Engine's table, as the Grids form deletes it (sap-cmd C06): SdbEdits.DeleteGridLine.
            foreach (var (key, old) in a.Where(kv => !b.ContainsKey(kv.Key) && !goneSystemNames.Contains(S(kv.Value, "CoordSys"))))
            {
                Handled("GRID LINES", old);
                var (cs, axis, id, at) = (S(old, "CoordSys"), S(old, "AxisDir"), S(old, "GridID"), D(old, S(old, "AxisDir") == "T" ? "TAngle" : "XRYZCoord"));
                Delete($"delete grid line {id} {axis} {N(at)} in {cs}", e => e.DeleteGridLine(cs, axis, id, at));
            }
            foreach (var r in T(was, "GRID LINES").Concat(T(now, "GRID LINES")).Where(r => r.ContainsKey("BubbleSize") || r.ContainsKey("AllVisible")))
                if (b.ContainsKey(Key(r)) && a.ContainsKey(Key(r)) && Line(a[Key(r)]) == Line(b[Key(r)])) Handled("GRID LINES", r);
            // A system's bubble size changed (define_grids bubble_size, every-option test 2026-12-15): it rides on the
            // system's first line on both sides (AsExported), so the first rows that give it are compared.
            foreach (var cs in T(now, "GRID LINES").Select(r => S(r, "CoordSys")).Distinct(StringComparer.OrdinalIgnoreCase).Where(x => !newSystems.Contains(x)))
            {
                string? Size(Dictionary<string, List<Dictionary<string, string>>> t) => T(t, "GRID LINES").Where(r => S(r, "CoordSys").Equals(cs, StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "BubbleSize")).FirstOrDefault(v => v.Length > 0);
                // Its Hide All Grid Lines, on the same first line: a change was passed over without a word (2026-12-23).
                Dictionary<string, string>? First(Dictionary<string, List<Dictionary<string, string>>> t) => T(t, "GRID LINES").Find(r => S(r, "CoordSys").Equals(cs, StringComparison.OrdinalIgnoreCase) && S(r, "AllVisible").Length > 0);
                if (First(was) is { } shownBefore && First(now) is { } shownAfter && Yes(shownBefore, "AllVisible") != Yes(shownAfter, "AllVisible"))
                    Do($"grid system {cs}: all grid lines {(Yes(shownAfter, "AllVisible") ? "shown" : "hidden")}", e => e.ChangeRow("GRID LINES", shownBefore, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["AllVisible"] = S(shownAfter, "AllVisible") }));
                if (Size(was) is { } before && Size(now) is { } after && Math.Abs(double.Parse(before, CultureInfo.InvariantCulture) - double.Parse(after, CultureInfo.InvariantCulture)) > 1e-9)
                {
                    foreach (var r in T(now, "GRID LINES").Where(r => S(r, "CoordSys").Equals(cs, StringComparison.OrdinalIgnoreCase) && r.ContainsKey("BubbleSize"))) Handled("GRID LINES", r);
                    foreach (var r in T(was, "GRID LINES").Where(r => S(r, "CoordSys").Equals(cs, StringComparison.OrdinalIgnoreCase) && r.ContainsKey("BubbleSize"))) Handled("GRID LINES", r);
                    var size = double.Parse(after, CultureInfo.InvariantCulture);
                    Do($"grid system {cs}: bubble size {N(size)}", e => e.SetGridBubbleSize(cs, size));
                }
            }
        }

        // Link properties (Define > Section Properties > Link/Support Properties): new ones and changes, from their rows (SdbEdits.LinkProperties).
        {
            var a = ByKey(was, "LINK PROPERTY DEFINITIONS 01 - GENERAL", "Link");
            (SdbEdits.LinkShape? Shape, string? Why, List<string> NotProven) Build(string name, Dictionary<string, string> r, List<(string Key, Dictionary<string, string> x)> typeRows)
            {
                var own = SdbEdits.LinkTypes.FirstOrDefault(t => t.Word.Equals(S(r, "LinkType"), StringComparison.OrdinalIgnoreCase)).Table;
                if (own is not null && typeRows.Where(x => !x.Key.Equals(own, StringComparison.OrdinalIgnoreCase) && !x.Key.StartsWith(SdbEdits.LinkHysteresisPrefix, StringComparison.OrdinalIgnoreCase)).Select(x => x.Key).Distinct().ToList() is { Count: > 0 } others)
                    return (null, $"link property {name} ({S(r, "LinkType")}) with rows in {string.Join(", ", others)}", []);
                var (shape, why, unproven) = SdbEdits.LinkOf(r, [.. typeRows.Select(x => x.x)], S(r, "Color") is { Length: > 0 } c ? Color(c) : 8421504);
                return (shape, why is null ? null : $"link property {name} ({why})", unproven);
            }
            foreach (var (name, r) in ByKey(now, "LINK PROPERTY DEFINITIONS 01 - GENERAL", "Link"))
            {
                // Every row of the link in its type's own table (02 - Linear, 04 - Damper, 07 - Rubber Isolator ...).
                var typeRows = now.Where(kv => kv.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("LINK PROPERTY DEFINITIONS 01 - GENERAL", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(kv => kv.Value.Where(x => S(x, "Link") == name).Select(x => (kv.Key, x))).ToList();
                if (a.TryGetValue(name, out var old))
                {
                    Handled("LINK PROPERTY DEFINITIONS 01 - GENERAL", r); Handled("LINK PROPERTY DEFINITIONS 01 - GENERAL", old);
                    var oldRows = was.Where(kv => kv.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("LINK PROPERTY DEFINITIONS 01 - GENERAL", StringComparison.OrdinalIgnoreCase))
                        .SelectMany(kv => kv.Value.Where(x => S(x, "Link") == name).Select(x => (kv.Key, x))).ToList();
                    var sameDirections = string.Join("\n", oldRows.Select(x => x.Key + ":" + Row(x.x)).Order(StringComparer.Ordinal)) == string.Join("\n", typeRows.Select(x => x.Key + ":" + Row(x.x)).Order(StringComparer.Ordinal));
                    if (Row(old) != Row(r) || !sameDirections)
                    {
                        foreach (var (t, x) in typeRows.Concat(oldRows)) Handled(t, x);
                        // A change in place, as P15a to P15b show it (SdbEdits.ChangeLinkProperty): built from the old rows and
                        // the new the way a new link is; a kind the writer cannot build stays refused by name.
                        var (asWas, whyWas, _) = Build(name, old, oldRows);
                        var (asNow, whyNow, unproven) = Build(name, r, typeRows);
                        if (asWas is null || asNow is null) No($"a change to link property {name}: {whyNow ?? whyWas}");
                        else { owned.Add(("Link", name)); Do($"change link property {name}", e => e.ChangeLinkProperty(name, asWas, asNow, unproven)); }
                    }
                    continue;
                }
                Handled("LINK PROPERTY DEFINITIONS 01 - GENERAL", r);
                // Every type and field of the saves is written (SdbEdits.LinkOf); another type is refused by name, once, with every row of it.
                foreach (var (t, x) in typeRows) Handled(t, x);
                owned.Add(("Link", name));
                var (shape, why, notProven) = Build(name, r, typeRows);
                if (shape is null) { No(why!); continue; }
                Do($"add {S(r, "LinkType")} link property {name}", e => e.AddLinkProperty(name, shape, notProven));
            }
            foreach (var (name, old) in a.Where(kv => !ByKey(now, "LINK PROPERTY DEFINITIONS 01 - GENERAL", "Link").ContainsKey(kv.Key)))
            {
                Handled("LINK PROPERTY DEFINITIONS 01 - GENERAL", old);
                foreach (var (t, rows) in was.Where(kv => kv.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase)))
                    foreach (var x in rows.Where(x => S(x, "Link") == name)) Handled(t, x);
                Delete($"delete link property {name}", e => e.DeleteLinkProperty(name));
            }
        }

        // A solid's gravity, surface and pore pressure loads (SdbEdits.SolidLoads, 2026-12-31): those of a solid are set together. A deleted solid's went with it.
        foreach (var (table, _, _, _, what) in SdbEdits.SolidLoadLists)
        {
            var (gone, added) = Diff(T(was, table), T(now, table));
            foreach (var solid in gone.Concat(added).Select(r => S(r, "Solid")).Distinct(StringComparer.Ordinal))
            {
                foreach (var r in gone.Concat(added).Where(r => S(r, "Solid") == solid)) Handled(table, r);
                if (!ByKey(now, "CONNECTIVITY - SOLID", "Solid").ContainsKey(solid)) continue;
                var rows = T(now, table).Where(r => S(r, "Solid") == solid).ToList();
                Do($"solid {solid}: {(rows.Count == 0 ? $"take off its {what}s" : string.Join(", ", rows.Select(r => $"{what} {string.Join(" ", r.Where(kv => kv.Key != "Solid" && kv.Value.Length > 0).Select(kv => kv.Value))}")))}", e => e.SetSolidLoads(solid, table, rows));
            }
        }

        // The springs along a frame (SdbEdits.FrameSprings, 2026-12-31): a frame's are set together.
        {
            const string springs = "FRAME SPRING ASSIGNMENTS";
            var (gone, added) = Diff(T(was, springs), T(now, springs));
            foreach (var frame in gone.Concat(added).Select(r => S(r, "Frame")).Distinct(StringComparer.Ordinal))
            {
                foreach (var r in gone.Concat(added).Where(r => S(r, "Frame") == frame)) Handled(springs, r);
                if (!ByKey(now, "CONNECTIVITY - FRAME", "Frame").ContainsKey(frame)) continue; // it went with its frame
                var rows = T(now, springs).Where(r => S(r, "Frame") == frame).ToList();
                Do($"frame {frame}: {(rows.Count == 0 ? "take off its springs" : string.Join(", ", rows.Select(r => $"spring {string.Join(" ", r.Where(kv => kv.Key != "Frame" && kv.Value.Length > 0).Select(kv => kv.Value))}")))}", e => e.SetFrameSprings(frame, rows));
            }
        }

        // An area's gravity, temperature and uniform-to-frame loads and its springs (Q1e, Q1f, Q1g and Q1l of P01, 2026-12-23): new ones go
        // after the last of their list; when one is changed or taken off, the area's are taken out and the ones it keeps put back. After the link
        // properties, which a spring may name.
        foreach (var (table, list, what) in AreaRecords)
        {
            var (gone, added) = Diff(T(was, table), T(now, table));
            foreach (var area in gone.Concat(added).Select(r => S(r, "Area")).Distinct(StringComparer.Ordinal))
            {
                var (off, on) = (gone.Where(r => S(r, "Area") == area).ToList(), added.Where(r => S(r, "Area") == area).ToList());
                foreach (var r in off.Concat(on)) Handled(table, r);
                if (off.Count > 0 && owned.Contains(("Area", area)) && on.Count == 0) continue;
                var rows = off.Count > 0 ? T(now, table).Where(r => S(r, "Area") == area).ToList() : on;
                Do($"area {area}: {(rows.Count == 0 ? $"take off its {what}s" : string.Join(", ", rows.Select(r => $"{what} {string.Join(" ", r.Where(kv => kv.Key != "Area" && kv.Value.Length > 0).Select(kv => kv.Value))}")))}", e =>
                {
                    if (off.Count > 0) e.ClearAreaList(area, list);
                    foreach (var r in rows)
                        switch (list)
                        {
                            case "AreaGravityLoads": e.AddAreaGravity(area, S(r, "LoadPat"), D(r, "MultiplierX"), D(r, "MultiplierY"), D(r, "MultiplierZ"), S(r, "CoordSys")); break;
                            case "AreaTemperatureLoads":
                                e.AddAreaTemperature(area, S(r, "LoadPat"), D(r, S(r, "Type") == "Gradient" ? "TempGrad3" : "Temp"), S(r, "Type"), S(r, "JtPattern")); break;
                            case "AreaUniformToFrameLoads":
                                e.AddAreaToFrame(area, S(r, "LoadPat"), D(r, "UnifLoad"), Directions.TryGetValue(S(r, "Dir"), out var dir) ? dir : throw new InvalidDataException($"area {area}: a uniform to frame load along {S(r, "Dir")}"), S(r, "DistType"), S(r, "CoordSys")); break;
                            case "AreaPorePressureLoads" or "AreaPressureLoads" or "AreaStrainLoads" or "AreaRotateLoads" or "AreaWindLoads": e.AddAreaOther(area, list, r); break;
                            default: e.AddAreaSpring(area, r); break;
                        }
                });
            }
        }

        // A column's or beam's rebar (SdbSave.ConcreteRebar), as PropFrame.SetRebarColumn and SetRebarBeam do.
        {
            var (wasColumns, wasBeams) = (ByKey(was, ConcreteColumn, "SectionName"), ByKey(was, ConcreteBeam, "SectionName"));
            foreach (var (table, wasSame, wasOther, other) in new[] { (ConcreteColumn, wasColumns, wasBeams, ConcreteBeam), (ConcreteBeam, wasBeams, wasColumns, ConcreteColumn) })
                foreach (var (name, r) in ByKey(now, table, "SectionName"))
                {
                    var old = wasSame.GetValueOrDefault(name);
                    var before = wasOther.GetValueOrDefault(name); // a column made a beam, or a beam a column
                    if (old is null && before is null && !owned.Contains(("SectionName", name)) || old is not null && Row(old) == Row(r) || r.Keys.Any(k => k.StartsWith("Engine ", StringComparison.Ordinal))) continue;
                    if (old is not null) Handled(table, old);
                    if (before is not null) Handled(other, before);
                    Handled(table, r);
                    if (table == ConcreteBeam) BeamRebarStep(name, r, Do); else ColumnRebarStep(name, r, Do);
                }
        }

        // General reference lines: a new straight one, as the General Reference Line tables import saves it, and the
        // last one deleted (sap-kinds-am R01/R02, sap-kind-abcm S00-C1, 2026-12-06). Any other line, or a change to one, is
        // refused by name: no save shows it.
        const string grl1 = "GENERAL REFERENCE LINE 01 - GENERAL", grl2 = "GENERAL REFERENCE LINE 02 - PLAN POINTS", grl3 = "GENERAL REFERENCE LINE 03 - ELEVATION POINTS";
        var wasLines = Groups(was, grl1, "GRLName");
        var nowLines = Groups(now, grl1, "GRLName");
        foreach (var t in new[] { grl1, grl2, grl3 })
            foreach (var r in T(was, t).Concat(T(now, t))) Handled(t, r);
        string LineRows(Dictionary<string, List<Dictionary<string, string>>> t, string name) =>
            string.Join(" | ", new[] { grl1, grl2, grl3 }.SelectMany(x => T(t, x).Where(r => S(r, "GRLName") == name).Select(Row)));
        // A line given another name keeps its place: a new name with the very rows of one that is gone.
        string Bare(Dictionary<string, List<Dictionary<string, string>>> t, string name) => LineRows(t, name).Replace("GRLName=" + name, "", StringComparison.Ordinal);
        var renamedLines = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in nowLines.Keys.Where(n => !wasLines.ContainsKey(n)).ToList())
            if (wasLines.Keys.FirstOrDefault(o => !nowLines.ContainsKey(o) && !renamedLines.Contains(o) && Bare(was, o) == Bare(now, name)) is { } old)
            {
                renamedLines.Add(old); renamedLines.Add(name);
                Do($"rename general reference line {old} to {name}", e => e.RenameReferenceLine(old, name));
            }
        // In the table's own order: a new line goes after the ones before it, as SAP2000 keeps them (DD2: GR1, GR2 ... GR30).
        foreach (var name in wasLines.Keys.Concat(nowLines.Keys).Distinct(StringComparer.Ordinal))
        {
            if (renamedLines.Contains(name)) continue;
            var changed = wasLines.ContainsKey(name) && nowLines.ContainsKey(name);
            if (changed && SameLine(T(was, grl1), T(now, grl1)) && SameLine(T(was, grl2), T(now, grl2)) && SameLine(T(was, grl3), T(now, grl3))) continue;
            if (!nowLines.ContainsKey(name)) { Delete($"delete general reference line {name}", e => e.DeleteReferenceLine(name)); continue; }
            var g = nowLines[name][0];
            var planPoints = T(now, grl2).Where(r => S(r, "GRLName") == name).ToList();
            var elevation = T(now, grl3).Where(r => S(r, "GRLName") == name).ToList();
            // Straight lines through two or more plan points with an elevation point (any Z) at each plan point's length
            // along (R01, S00-C1; sap-kind-cd R03 three points, R04 Z 2).
            var along = new List<double> { 0 };
            for (var k = 1; k < planPoints.Count; k++) along.Add(along[^1] + Math.Sqrt(Math.Pow(D(planPoints[k], "X") - D(planPoints[k - 1], "X"), 2) + Math.Pow(D(planPoints[k], "Y") - D(planPoints[k - 1], "Y"), 2)));
            static bool Straight(Dictionary<string, string> r) => S(r, "CurveType") is "" or "None" or "NONE";
            // Tonight's P2 (2026-12-14) changed DiscAngle (5 to 1) and the colour (Magenta to Green) each in its own place.
            var lineColour = SdbModel.Colors.FirstOrDefault(kv => kv.Value.Equals(S(g, "Color"), StringComparison.OrdinalIgnoreCase));
            // Any other line, and a change to one (DD2, DD3 of 2026-12-23): a line in another system, elevation points that are not at
            // the plan points, a Circular Curve at a plan point and a Highway Curve at an elevation one, the only curve words
            // SAP2000 26.3's tables took of the 22 tried.
            // MD of 2026-12-31 showed the rest: Highway, Parabolic, Bezier and BSpline Curves in plan.
            static SdbEdits.ReferenceCurve? CurveOf(Dictionary<string, string> r)
            {
                if (Straight(r)) return SdbEdits.ReferenceCurve.None;
                var kind = Array.Find(SdbEdits.ReferenceCurves, c => c.Word.Equals(S(r, "CurveType"), StringComparison.OrdinalIgnoreCase)).Kind;
                // A curve's row has only the values of its own kind.
                double Has(string k) => S(r, k).Length > 0 ? D(r, k) : 0;
                return kind == 0 || kind == 1 && !(Has("Radius") > 0) || kind == 2 && !(Has("CurveLength") > 0) ? null
                    : new(kind, Has("CurveLength"), Has("Radius"), Has("AngleSym"), Has("SlopeRate"), (int)Has("NumContPts"), (int)Has("NumDiscPts"), (int)Has("CurveOrder"));
            }
            var simple = !(nowLines[name].Count != 1 || S(g, "CoordSys") is not ("" or "GLOBAL" or "Global")
                || S(g, "Visible") is not ("" or "Yes" or "YES") || planPoints.Count < 2 || along.Skip(1).Zip(along).Any(p => p.First <= p.Second) || !planPoints.All(Straight) || elevation.Count != planPoints.Count || !elevation.All(Straight)
                || elevation.Select((r, k) => Math.Abs(D(r, "S") - along[k]) > 1e-6 * Math.Max(1, along[^1])).Any(b => b));
            if (changed || !simple)
            {
                if (nowLines[name].Count != 1 || S(g, "Color").Length > 0 && lineColour.Value is null || !(D(g, "DiscAngle") > 0) || !(D(g, "DiscLength") > 0) || planPoints.Count < 2 || elevation.Count < 2
                    || planPoints.Exists(r => CurveOf(r) is null) || elevation.Exists(r => CurveOf(r) is null))
                { No($"general reference line {name} ({LineRows(now, name)}): a Circular Curve has a radius and a Highway Curve a length"); continue; }
                var (sys, pts, els) = (S(g, "CoordSys"), planPoints.Select(r => new SdbEdits.ReferencePlanPoint(D(r, "X"), D(r, "Y"), CurveOf(r))).ToList(),
                    elevation.Select(r => new SdbEdits.ReferenceElevationPoint(D(r, "S"), D(r, "Z"), CurveOf(r))).ToList());
                var (dl, da, shown) = (D(g, "DiscLength"), D(g, "DiscAngle"), S(g, "Visible") is "" or "Yes" or "YES");
                long? colour = lineColour.Value is null ? null : lineColour.Key;
                Do($"{(changed ? "change" : "add")} general reference line {name} through {pts.Count} plan points and {els.Count} elevation points", e => e.SetReferenceLine(name, sys, pts, els, dl, da, colour, shown));
                continue;
            }
            if (nowLines[name].Count != 1 || S(g, "CoordSys") is not ("" or "GLOBAL" or "Global") || S(g, "Color").Length > 0 && lineColour.Value is null
                || S(g, "Visible") is not ("" or "Yes" or "YES") || !(D(g, "DiscAngle") > 0) || !(D(g, "DiscLength") > 0)
                || planPoints.Count < 2 || along.Skip(1).Zip(along).Any(p => p.First <= p.Second) || !planPoints.All(Straight) || elevation.Count != planPoints.Count || !elevation.All(Straight)
                || elevation.Select((r, k) => Math.Abs(D(r, "S") - along[k]) > 1e-6 * Math.Max(1, along[^1])).Any(b => b))
            { No($"general reference line {name} ({LineRows(now, name)}): only a straight line with an elevation point at each plan point, GLOBAL, one of SAP2000's colours and visible was in the saves"); continue; }
            var linePlan = planPoints.Select(r => (D(r, "X"), D(r, "Y"))).ToList();
            var heights = elevation.Select(r => D(r, "Z")).ToList();
            var disc = D(g, "DiscLength");
            var discAngle = D(g, "DiscAngle");
            long? colourNumber = lineColour.Value is null ? null : lineColour.Key;
            var (x1, y1, x2, y2) = (linePlan[0].Item1, linePlan[0].Item2, linePlan[^1].Item1, linePlan[^1].Item2);
            if (linePlan.Count == 2 && heights.All(h => h == 0))
                Do($"add general reference line {name} from ({N(x1)}, {N(y1)}) to ({N(x2)}, {N(y2)})", e => e.AddReferenceLine(name, linePlan, heights, disc, discAngle, colourNumber));
            else
                Do($"add general reference line {name} through {linePlan.Count} points", e => e.AddReferenceLine(name, linePlan, heights, disc, discAngle, colourNumber));
            bool SameLine(List<Dictionary<string, string>> a, List<Dictionary<string, string>> b) =>
                a.Where(r => S(r, "GRLName") == name).Select(Plain).SequenceEqual(b.Where(r => S(r, "GRLName") == name).Select(Plain));
            // The Engine's rows and the file's may write a number or a word differently (5 and 5.0, YES and Yes).
            static string Plain(Dictionary<string, string> r) => string.Join(";", r.Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Select(kv => kv.Key.ToUpperInvariant() + "=" + Value(kv.Value).ToUpperInvariant()));
        }

        // SAP2000 objects whose .SDB records no SAP2000 save shows yet: refused by their own name, not row by row
        // (every-command test 2026-12-06).
        foreach (var (what, rows) in Uncaptured(was, now))
        {
            foreach (var (table, row) in rows) Handled(table, row);
            // A new Moment M3 hinge property with SAP2000's Steel defaults, or the deletion of one, is written (P9 CPM-H9).
            if (what.StartsWith("frame hinge property ", StringComparison.Ordinal))
            {
                var hinge = what["frame hinge property ".Length..].Split(" (")[0];
                bool Has(Dictionary<string, List<Dictionary<string, string>>> t) => t.Any(kv => kv.Key.StartsWith("HINGES DEF ", StringComparison.OrdinalIgnoreCase) && kv.Value.Any(r => S(r, "HingeName") == hinge));
                if (Has(now) && HingeM3Of(now, hinge) is { } m3)
                {
                    if (!Has(was)) { Do($"add hinge property {hinge}", e => e.AddHingeM3(hinge, m3)); continue; }
                    // The points, acceptance and general fields of a Moment M3 hinge changed (S14b from S14a, 2026-12-22).
                    if (HingeM3Of(was, hinge) is not null) { Do($"hinge property {hinge}'s values", e => e.SetHingeM3(hinge, m3)); continue; }
                }
                // SAP2000's other hinge types, with its own values (S10, 2026-12-22).
                if (!Has(was) && Has(now) && HingeKindOf(now, hinge, whole: true) is { } hk) { Do($"add hinge property {hinge} ({hk.What})", e => e.AddHingeOfKind(hinge, hk)); continue; }
                // Every other hinge, new or changed: force controlled, interacting, fibre, parametric (Z1, Z2, 2026-12-23).
                if (Has(now)) { var own = HingeRowsFor(now, hinge); Do($"{(Has(was) ? "change" : "add")} hinge property {hinge}", e => e.PutHingeRows(hinge, own)); continue; }
                if (Has(was) && !Has(now)) { Delete($"delete hinge property {hinge}", e => e.DeleteHingeProperty(hinge)); continue; }
            }
            // A new frequency dependent link with the window's defaults (its "01 - General" row only: colour, GUID, notes),
            // or the deletion of one, is written (P1 CPM-FD1, pc-captures/tonight 2026-12-14), and so are frequency points of
            // every direction and between two ("02 - Details", S14c FD1 and V4's three, 2026-12-22, and Y3b's U1R2, 2026-12-23).
            if (what.StartsWith("frequency dependent link property ", StringComparison.Ordinal))
            {
                var fd = what["frequency dependent link property ".Length..].Split(" (")[0];
                List<(string Table, Dictionary<string, string> Row)> Of(Dictionary<string, List<Dictionary<string, string>>> t) =>
                    [.. t.Where(kv => kv.Key.StartsWith("LINK FREQUENCY DEPENDENT PROPERTIES", StringComparison.OrdinalIgnoreCase))
                        .SelectMany(kv => kv.Value.Where(r => S(r, "Link") == fd).Select(r => (kv.Key, r)))];
                var (had, has) = (Of(was), Of(now));
                var general = has.Where(x => x.Table.Equals("LINK FREQUENCY DEPENDENT PROPERTIES 01 - GENERAL", StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
                var details = has.Where(x => x.Table.Equals("LINK FREQUENCY DEPENDENT PROPERTIES 02 - DETAILS", StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
                static string Of2(Dictionary<string, string> d, string what) => SdbEdits.FdField(S(d, "DOF").ToUpperInvariant()) + what;
                bool Nought(string v) => v.Length == 0 || Value(v) == "0";
                if (general.Count == 1 && general.Count + details.Count == has.Count && S(general[0], "Color").Length > 0
                    && general[0].All(kv => kv.Value.Length == 0 || kv.Key is "Link" or "Color" or "GUID" or "Notes")
                    && details.All(d => SdbEdits.FdDofs.Contains(S(d, "DOF").ToUpperInvariant()) && S(d, "Frequency").Length > 0
                        && d.All(kv => kv.Key is "Link" or "DOF" or "Frequency" || kv.Key == Of2(d, "K") || kv.Key == Of2(d, "C") || Nought(kv.Value))))
                {
                    var r = general[0];
                    double Of1(Dictionary<string, string> d, string k) => S(d, k).Length == 0 ? 0 : D(d, k);
                    var points = details.Select(d => new SdbEdits.FdPoint(D(d, "Frequency"), Of1(d, Of2(d, "K")), Of1(d, Of2(d, "C")), S(d, "DOF").ToUpperInvariant())).ToList();
                    if (had.Count == 0) Do($"add frequency dependent link property {fd}", e => e.AddFdLink(fd, Color(S(r, "Color")), S(r, "GUID"), S(r, "Notes"), points));
                    else Do($"frequency dependent link property {fd}'s values", e => e.SetFdLink(fd, Color(S(r, "Color")), S(r, "GUID"), S(r, "Notes"), points));
                    continue;
                }
                if (had.Count > 0 && has.Count == 0) { Delete($"delete frequency dependent link property {fd}", e => e.DeleteFdLink(fd)); continue; }
            }
            No(what);
        }
        foreach (var (what, step) in hingeAssigns) Do(what, step);

        // Any other changed value of a row both have, where SAP2000's own save showed that field changed alone.
        foreach (var (table, proven) in SdbEdits.ProvenFields)
        {
            var a = T(was, table); var b = T(now, table);
            if (a.Count != b.Count || a.Count == 0) continue;
            for (var i = 0; i < a.Count; i++)
            {
                if (Row(a[i]) == Row(b[i])) continue;
                // Notes the Engine's row leaves out are the file's, kept (a form that changes a section keeps its notes).
                var changed = b[i].Where(kv => S(a[i], kv.Key) != kv.Value && !(kv.Value.Length == 0 && kv.Key.Equals("Notes", StringComparison.OrdinalIgnoreCase))).Select(kv => kv.Key)
                    .Concat(a[i].Keys.Where(k => !b[i].ContainsKey(k) && !k.Equals("Notes", StringComparison.OrdinalIgnoreCase))).Distinct().ToList();
                if (changed.Count == 0 || !changed.All(c => proven.Contains(c, StringComparer.OrdinalIgnoreCase))) continue;
                if (handled.Contains(table + "|" + Row(b[i]))) continue;
                Handled(table, a[i]); Handled(table, b[i]);
                var (t, row) = (table, i);
                foreach (var c in changed) { var v = S(b[i], c); Do($"{table} row {i + 1}: {c} = {v}", e => e.SetField(t, row, c, v)); }
            }
        }

        // New tendons: a straight level one between two joints, as the four tendon tables import saves it (sap-kinds-am
        // T01 on Model-B, sap-kind-abcm P01-B2 on the pile model, 2026-12-06). Any other new tendon is refused by name with
        // what the saves did not show; a change to a tendon the file has is left to the comparison below.
        var wasTendonObjects = ByKey(was, "CONNECTIVITY - TENDON", "Tendon");
        const string TendonAxes = "TENDON LOCAL AXES ASSIGNMENTS 1 - TYPICAL";
        var tendonsDone = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, r) in ByKey(now, "CONNECTIVITY - TENDON", "Tendon").Where(kv => kv.Key.Length > 0 && !wasTendonObjects.ContainsKey(kv.Key)))
        {
            tendonsDone.Add(name);
            foreach (var (t, rows) in now)
                foreach (var x in rows) if (S(x, "Tendon") == name || S(x, "Frame") == name && S(x, "Tendon").Equals("Yes", StringComparison.OrdinalIgnoreCase)) Handled(t, x);
            var sect = T(now, "TENDON SECTION ASSIGNMENTS").FirstOrDefault(x => S(x, "Tendon") == name);
            var general = T(now, "TENDON LAYOUT DATA 01 - GENERAL").FirstOrDefault(x => S(x, "Tendon") == name);
            var segs = T(now, "TENDON LAYOUT DATA 02 - SEGMENTS").Where(x => S(x, "Tendon") == name).ToList();
            var (ji, jj) = (S(r, "JointI"), S(r, "JointJ"));
            var ends = new[] { ji, jj }.Select(j => nowJoints.TryGetValue(j, out var jr) ? Xyz(jr) : ((double, double, double)?)null).ToList();
            var maxDisc = general is not null && S(general, "MaxDiscLen").Length > 0 ? D(general, "MaxDiscLen") : 1.524;
            // Its loads, prestress, temperatures and force limits have steps of their own, after it is drawn (TQ1 to TQ5, 2026-12-23).
            // Other tables of the tendon (its modifiers, output stations...) were not in the saves.
            // SAP2000 keys some tendon tables by Frame with Tendon=Yes (local axes, tension limits, temperatures, loads:
            // SapOtherObjects.ByFrame): a new tendon's Local Axis Rotation 30 in "Tendon Local Axes Assignments 1" was
            // saved without it and said Saved (Draw Tendon on Model-B, cloud .SDB run 2026-12-17), so those count too.
            static bool OfTendon(Dictionary<string, string> x, string n) => S(x, "Tendon") == n || S(x, "Frame") == n && S(x, "Tendon").Equals("Yes", StringComparison.OrdinalIgnoreCase);
            var others = now.Where(kv => kv.Key is not ("CONNECTIVITY - TENDON" or "TENDON SECTION ASSIGNMENTS" or "TENDON LAYOUT DATA 01 - GENERAL" or "TENDON LAYOUT DATA 02 - SEGMENTS" or TendonAxes or TendonForces or ForceLimits) && !FrameKinds.Any(end => kv.Key == "FRAME" + end || kv.Key == "TENDON" + end)
                && kv.Value.Any(x => OfTendon(x, name))).Select(kv => kv.Key).ToList();
            // Its local axis angle is kept as a frame's (S11 CPM-TN at 30 against P20c's at 0, 2026-12-22); advanced axes are not learnt.
            var axes = T(now, TendonAxes).Where(x => OfTendon(x, name)).ToList();
            if (axes.Any(x => Yes(x, "AdvanceAxes")) || axes.Count > 1) others.Add(TendonAxes);
            var angle = axes.Count == 1 && S(axes[0], "Angle").Length > 0 ? D(axes[0], "Angle") : 0;
            // Segments after the start: Linear, or a Parabola Intermediate Point and its Parabola End Point (sap-tendon-shapes
            // P1-P3, S1-S2 on the pile model and Model-B, sloping and level, Ehab 2026-12-07); the last ends at joint J.
            // Its ends may stand off the joints, square to the line between them (S4a, 2026-12-22): AddTendon checks that.
            var path = TendonPath(segs);
            if (sect is null || path is null || ends.Contains(null) || others.Count > 0)
            { No($"tendon {name} ({string.Join(", ", segs.Select(x => S(x, "SegType")))}{(others.Count > 0 ? "; " + string.Join(", ", others) : "")}): only a tendon from joint I to joint J of linear, parabola and circle segments was in the saves"); continue; }
            var section = S(sect, "TendonSect");
            var start = (D(segs[0], "XGlobal"), D(segs[0], "YGlobal"), D(segs[0], "ZGlobal"));
            Draw($"add tendon {name} from {ji} to {jj} ({section}{(path.Count > 1 ? $", {path.Count} segments" : "")})", e => { e.AddTendon(name, ji, jj, section, maxDisc, path, start); if (angle != 0) e.SetFrameLocalAngle(name, angle); });
            if (general is not null && S(general, "LoadGroup") is { Length: > 0 } loads && !loads.Equals("ALL", StringComparison.OrdinalIgnoreCase)) Do($"tendon {name}: loads group {loads}", e => e.SetTendonLoadGroup(name, loads));
        }

        // A tendon the file has given another shape in Tendon Data (Quick Start, the Parabolic Calculator or its points typed;
        // S4a, 2026-12-22), or another group to load (TQ1).
        const string Layout1 = "TENDON LAYOUT DATA 01 - GENERAL", Layout2 = "TENDON LAYOUT DATA 02 - SEGMENTS";
        foreach (var name in wasTendonObjects.Keys.Where(n => n.Length > 0 && !tendonsDone.Contains(n) && !owned.Contains(("Tendon", n))))
        {
            List<Dictionary<string, string>> Of(Dictionary<string, List<Dictionary<string, string>>> t, string table) => T(t, table).Where(x => S(x, "Tendon") == name).ToList();
            var (a, b, ga, gb) = (Of(was, Layout2), Of(now, Layout2), Of(was, Layout1).FirstOrDefault(), Of(now, Layout1).FirstOrDefault());
            if (gb is null || ga is null) continue;
            if (S(ga, "LoadGroup") != S(gb, "LoadGroup"))
            {
                // One that loaded a group now deleted loads ALL by itself (TQ1D).
                var (from, to) = (S(ga, "LoadGroup"), S(gb, "LoadGroup"));
                Handled(Layout1, ga); Handled(Layout1, gb);
                if (!(to == "ALL" && owned.Contains(("GroupName", from)))) Do($"tendon {name}: loads group {to}", e => e.SetTendonLoadGroup(name, to));
            }
            if (b.Count == 0) continue;
            static string Say(Dictionary<string, string> x) => string.Join(" ", S(x, "SegType"), S(x, "XGlobal"), S(x, "YGlobal"), S(x, "ZGlobal"));
            if (a.Select(Say).SequenceEqual(b.Select(Say)) && S(ga, "MaxDiscLen") == S(gb, "MaxDiscLen")) continue;
            var path = TendonPath(b);
            if (path is null)
            {
                // A curve cut short: SAP2000 opened such a file (Model-B-01, P01plus-09 and -13, 2026-12-24) but answered that it was not right.
                if (a.Select(x => S(x, "SegType")).SequenceEqual(b.Select(x => S(x, "SegType")))) continue;
                foreach (var x in a.Concat(b)) Handled(Layout2, x);
                Handled(Layout1, ga); Handled(Layout1, gb);
                refused.Add($"tendon {name} as {string.Join(", ", b.Select(x => S(x, "SegType")))} is not a whole shape: it begins with its start, and a parabola or a circle has a middle point and then its end point, so give both");
                continue;
            }
            foreach (var x in a.Concat(b)) Handled(Layout2, x);
            Handled(Layout1, ga); Handled(Layout1, gb);
            var (start, disc) = ((D(b[0], "XGlobal"), D(b[0], "YGlobal"), D(b[0], "ZGlobal")), D(gb, "MaxDiscLen"));
            Do($"tendon {name}: a new shape of {path.Count} segment{(path.Count == 1 ? "" : "s")}", e => e.SetTendonShape(name, disc, start, path));
        }

        // A tendon the file has turned, or put back to its default axes (Assign > Tendon > Local Axes): its angle is where S11's is.
        foreach (var name in wasTendonObjects.Keys.Where(n => n.Length > 0 && !tendonsDone.Contains(n) && !owned.Contains(("Tendon", n))))
        {
            const string Axes = "TENDON LOCAL AXES ASSIGNMENTS 1 - TYPICAL";
            var (had, has) = (T(was, Axes).Where(x => S(x, "Tendon") == name).ToList(), T(now, Axes).Where(x => S(x, "Tendon") == name).ToList());
            if (had.Count > 1 || has.Count > 1 || had.Concat(has).Any(x => Yes(x, "AdvanceAxes"))) continue;
            double Turn(List<Dictionary<string, string>> x) => x.Count == 1 ? Z(x[0], "Angle") : 0;
            var (before, after) = (Turn(had), Turn(has));
            if (had.Count + has.Count == 0 || before == after && had.Count == has.Count) continue;
            foreach (var x in had.Concat(has)) Handled(Axes, x);
            if (before != after) Do($"tendon {name} local axis angle {N(before)} -> {N(after)}", e => e.SetFrameLocalAngle(name, after));
        }

        // A tendon the file has given another section (TendonObj.SetProperty, P20d from P20c, 2026-12-16): SAP2000 changed
        // only the section's place in the tendon's record; its cable data stayed (SdbEdits.SetTendonSection).
        var wasTendonSects = T(was, "TENDON SECTION ASSIGNMENTS").GroupBy(x => S(x, "Tendon")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var r in T(now, "TENDON SECTION ASSIGNMENTS"))
        {
            var name = S(r, "Tendon");
            if (tendonsDone.Contains(name) || !wasTendonSects.TryGetValue(name, out var w) || S(w, "TendonSect") == S(r, "TendonSect")) continue;
            Handled("TENDON SECTION ASSIGNMENTS", r); Handled("TENDON SECTION ASSIGNMENTS", w);
            var (from, to) = (S(w, "TendonSect"), S(r, "TendonSect"));
            Do($"tendon {name} section {from} -> {to}", e => e.SetTendonSection(name, to));
        }

        // New tendons the step above did not take: no SAP2000 save shows their .SDB records yet, so they are refused by name,
        // one line per kind. New cables and cable sections (AddCable, AddCableSection, saves C01-C04) and solids
        // (sap-kinds-am S01 to S06) are written above.
        // New links between two joints, as SAP2000 26.3 saved CPM-L1 in P19a (LinkObj.AddByPoint, pc-captures/sap-forms/P19,
        // 2026-12-16; SdbEdits.AddLink): its connectivity and its property, with no frequency dependent property and a
        // property modifier of 1. A one-joint link, or a link with rows in any other table (local axes, loads, masses...),
        // is refused by name: P19a did not show them.
        PanelZoneSteps(was, now, Do, No, Handled);
        const string LinkAxes1 = "LINK LOCAL AXES ASSIGNMENTS 1 - TYPICAL", LinkAxes2 = "LINK LOCAL AXES ASSIGNMENTS 2 - ADVANCED";
        (double Angle, Dictionary<string, string>? Advanced) LinkAxes(Dictionary<string, List<Dictionary<string, string>>> t, string link) =>
            (T(t, LinkAxes1).FirstOrDefault(x => S(x, "Link") == link) is { } r ? D(r, "Angle") : 0, T(t, LinkAxes2).FirstOrDefault(x => S(x, "Link") == link));
        // A link's loads: gravity, a deformation and a target force (C2f, 2026-12-23).
        (string Table, string List)[] linkLoads = [("LINK LOADS - GRAVITY", "LinkGravityLoads"), ("LINK LOADS - DEFORMATION", "LinkDeformationLoads"), ("LINK LOADS - TARGET FORCE", "LinkTargetForceLoads")];
        void LinkLoads(string link, string table, bool had)
        {
            var kind = linkLoads.First(x => x.Table.Equals(table, StringComparison.OrdinalIgnoreCase)).List;
            var rows = T(now, table).Where(x => S(x, "Link") == link).ToList();
            Do($"link {link}: {table} {(rows.Count == 0 ? "taken off" : string.Join("; ", rows.Select(x => string.Join(" ", x.Where(kv => kv.Key != "Link" && !kv.Key.StartsWith("Include", StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Value)))))}", e =>
            {
                if (had) e.ClearLinkLoads(link, kind);
                foreach (var x in rows)
                    if (kind == "LinkGravityLoads") e.AddLinkGravity(link, S(x, "LoadPat"), D(x, "MultiplierX"), D(x, "MultiplierY"), D(x, "MultiplierZ"), S(x, "CoordSys"));
                    else
                    {
                        string[] names = kind == "LinkDeformationLoads" ? ["U1", "U2", "U3", "R1", "R2", "R3"] : ["P", "V2", "V3", "T", "M2", "M3"];
                        e.AddLinkDeformation(link, S(x, "LoadPat"), [.. names.Select(k => S(x, k).Length > 0 && !S(x, "Include" + k).Equals("No", StringComparison.OrdinalIgnoreCase) || S(x, "Include" + k).Equals("Yes", StringComparison.OrdinalIgnoreCase) ? D(x, k) : (double?)null)],
                            kind == "LinkDeformationLoads" ? null : [.. names.Select(k => S(x, "RelLoc" + k).Length > 0 ? D(x, "RelLoc" + k) : 0.5)]);
                    }
            });
        }
        var wasLinkObjects = ByKey(was, "CONNECTIVITY - LINK", "Link");
        foreach (var (name, r) in ByKey(now, "CONNECTIVITY - LINK", "Link").Where(kv => kv.Key.Length > 0 && !wasLinkObjects.ContainsKey(kv.Key)))
        {
            tendonsDone.Add(name);
            foreach (var (t, rows) in now)
                foreach (var x in rows) if (S(x, "Link") == name) Handled(t, x);
            var assign = T(now, "LINK PROPERTY ASSIGNMENTS").Where(x => S(x, "Link") == name).ToList();
            var prop = assign.Count == 1 ? S(assign[0], "LinkProp") : "";
            var (ji, jj) = (S(r, "JointI"), S(r, "JointJ"));
            var modifier = assign.Count == 1 && S(assign[0], "PropMod").Length > 0 ? D(assign[0], "PropMod") : 1;
            var (axes1, axes2) = LinkAxes(now, name);
            var others = now.Where(kv => kv.Key.ToUpperInvariant() is not ("CONNECTIVITY - LINK" or "LINK PROPERTY ASSIGNMENTS" or LinkAxes1 or LinkAxes2) && !linkLoads.Any(x => x.Table.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)) && kv.Value.Any(x => S(x, "Link") == name)).Select(kv => kv.Key).ToList();
            if (jj.Length == 0) jj = ji; // a one-joint link
            if (prop.Length == 0 || ji.Length == 0 || others.Count > 0)
            {
                No($"new link {name} ({(ji == jj || jj.Length == 0 ? "one joint" : $"{ji} to {jj}")}{(prop.Length > 0 ? ", " + prop : ", no property")}" +
                    $"{(others.Count > 0 ? "; " + string.Join(", ", others) : "")}): only a link between two joints with a property was in the saves (P19a)");
                continue;
            }
            var fd = S(assign[0], "LinkFDProp") is { Length: > 0 } given && given != "None" ? given : null;
            Do($"add link {name} from {ji} to {jj} ({prop}{(fd is null ? "" : ", " + fd)})", e => { e.AddLink(name, ji, jj, prop); if (fd is not null) e.SetLinkFdProperty(name, fd); if (modifier != 1) e.SetLinkModifier(name, modifier); if (axes1 != 0 || axes2 is not null) e.SetLocalAxes("Link", name, axes1, axes2); });
            foreach (var (t, _) in linkLoads) if (T(now, t).Any(x => S(x, "Link") == name)) LinkLoads(name, t, had: false);
            foreach (var g in T(now, "GROUPS 2 - ASSIGNMENTS").Where(x => S(x, "ObjectType") == "Link" && S(x, "ObjectLabel") == name && S(x, "GroupName") != "ALL").Select(x => S(x, "GroupName"))) Do($"link {name} into group {g}", e => e.AddToGroup(g, "Link", name));
        }
        // A link the file has, given another link property (LinkObj.SetProperty), is written as SAP2000 26.3 saved it in P20a
        // (pc-captures/sap-forms/P20, 2026-12-16; SdbEdits.SetLinkProperty) when that is all that changed: its frequency
        // dependent property (X4c) and its modifier (Y3c, 2026-12-23) go the same way. Any other change of a link the file has (its joints,
        // local axes, loads, masses...) has no save yet, so it is refused by name with what changed.
        foreach (var (name, old) in wasLinkObjects.Where(kv => kv.Key.Length > 0 && !goneLinks.Contains(kv.Key)))
        {
            var changed = was.Keys.Union(now.Keys, StringComparer.OrdinalIgnoreCase).Where(t => t.StartsWith("LINK", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase)
                    && !t.StartsWith("LINK FREQUENCY", StringComparison.OrdinalIgnoreCase) || t.Equals("CONNECTIVITY - LINK", StringComparison.OrdinalIgnoreCase))
                .Where(t => string.Join("\n", T(was, t).Where(x => S(x, "Link") == name).Select(Row).Order(StringComparer.Ordinal)) != string.Join("\n", T(now, t).Where(x => S(x, "Link") == name).Select(Row).Order(StringComparer.Ordinal)))
                .ToList();
            if (changed.Count == 0) continue;
            foreach (var t in changed)
            {
                foreach (var x in T(was, t).Where(x => S(x, "Link") == name)) Handled(t, x);
                foreach (var x in T(now, t).Where(x => S(x, "Link") == name)) Handled(t, x);
            }
            var (pw, pn) = (T(was, "LINK PROPERTY ASSIGNMENTS").FirstOrDefault(x => S(x, "Link") == name), T(now, "LINK PROPERTY ASSIGNMENTS").FirstOrDefault(x => S(x, "Link") == name));
            static double Mod(Dictionary<string, string> a) => S(a, "PropMod").Length == 0 ? 1 : D(a, "PropMod");
            static string Fd(Dictionary<string, string> a) => S(a, "LinkFDProp") is { Length: > 0 } f ? f : "None";
            // Its two joints changed places and nothing else of its own row did: reversed (its axes go with it).
            if (changed.Any(t => t.Equals("CONNECTIVITY - LINK", StringComparison.OrdinalIgnoreCase)) && ByKey(now, "CONNECTIVITY - LINK", "Link").TryGetValue(name, out var turned)
                && S(old, "JointI") != S(old, "JointJ") && S(old, "JointI") == S(turned, "JointJ") && S(old, "JointJ") == S(turned, "JointI"))
            {
                changed.RemoveAll(t => t.Equals("CONNECTIVITY - LINK", StringComparison.OrdinalIgnoreCase) || t.Equals(LinkAxes1, StringComparison.OrdinalIgnoreCase) || t.Equals(LinkAxes2, StringComparison.OrdinalIgnoreCase));
                var (angle, row) = LinkAxes(now, name);
                Do($"reverse link {name} (joint {S(old, "JointI")} to {S(old, "JointJ")})", e => e.ReverseLink(name, angle, row));
                if (changed.Count == 0) continue;
            }
            // On other joints, one or both.
            if (changed.Contains("CONNECTIVITY - LINK", StringComparer.OrdinalIgnoreCase) && T(now, "CONNECTIVITY - LINK").Find(x => S(x, "Link") == name) is { } there && S(there, "JointI").Length > 0)
            {
                changed.RemoveAll(t => t.Equals("CONNECTIVITY - LINK", StringComparison.OrdinalIgnoreCase) || t.Equals(LinkAxes1, StringComparison.OrdinalIgnoreCase) || t.Equals(LinkAxes2, StringComparison.OrdinalIgnoreCase));
                var (angle, row) = LinkAxes(now, name);
                var (one, two) = (S(there, "JointI"), S(there, "JointJ").Length > 0 ? S(there, "JointJ") : S(there, "JointI"));
                Do($"link {name} on joints {one} and {two}", e => e.SetLinkJoints(name, one, two, angle, row));
                if (changed.Count == 0) continue;
            }
            if (changed.RemoveAll(t => t.Equals(LinkAxes1, StringComparison.OrdinalIgnoreCase) || t.Equals(LinkAxes2, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                var (angle, row) = LinkAxes(now, name);
                Do($"link {name}'s local axes", e => e.SetLocalAxes("Link", name, angle, row));
                if (changed.Count == 0) continue;
            }
            foreach (var (t, _) in linkLoads) if (changed.RemoveAll(c => c.Equals(t, StringComparison.OrdinalIgnoreCase)) > 0) LinkLoads(name, t, had: true);
            if (changed.Count == 0) continue;
            if (changed is ["LINK PROPERTY ASSIGNMENTS"] && pw is not null && pn is not null && S(pn, "LinkProp").Length > 0 && (S(pw, "LinkProp") != S(pn, "LinkProp") || Fd(pw) != Fd(pn) || Mod(pw) != Mod(pn))
                && T(was, "LINK PROPERTY ASSIGNMENTS").Count(x => S(x, "Link") == name) == 1 && T(now, "LINK PROPERTY ASSIGNMENTS").Count(x => S(x, "Link") == name) == 1)
            {
                var (from, to) = (S(pw, "LinkProp"), S(pn, "LinkProp"));
                if (from != to) Do($"link {name}'s property {from} -> {to}", e => e.SetLinkProperty(name, to));
                // Its frequency dependent property (X4c, 2026-12-22).
                if (Fd(pw) != Fd(pn)) Do($"link {name}'s frequency dependent property {Fd(pw)} -> {Fd(pn)}", e => e.SetLinkFdProperty(name, Fd(pn) == "None" ? null : Fd(pn)));
                if (Mod(pw) != Mod(pn)) Do($"link {name}'s property modifier {Mod(pw).ToString(CultureInfo.InvariantCulture)} -> {Mod(pn).ToString(CultureInfo.InvariantCulture)}", e => e.SetLinkModifier(name, Mod(pn)));
                continue;
            }
            var what = pw is not null && pn is not null && S(pw, "LinkProp") != S(pn, "LinkProp") ? $"its property {S(pw, "LinkProp")} to {S(pn, "LinkProp")}, with {string.Join(", ", changed)}" : string.Join(", ", changed);
            No($"a change to link {name} ({what}): no SAP2000 26.3 save shows a link changed but for its properties (P20a, X4c)");
        }

        NewObjects(was, now, refused, Handled, tendonsDone);

        // Floor vibration excitation sets and Moving Load Case Results Saved (S02, 2026-12-22), after the joints and cases.
        {
            const string ft = "FLOOR VIBRATION EXCITATION SETS", rt = "BRIDGE RESPONSE";
            var (hadF, hasF) = (ByKey(was, ft, "Name"), ByKey(now, ft, "Name"));
            foreach (var (name, r) in hadF.Where(kv => !hasF.ContainsKey(kv.Key))) { Handled(ft, r); Do($"delete floor vibration set {name}", e => e.DeleteFloorVibrationSet(name)); }
            foreach (var (name, r) in hasF)
            {
                if (hadF.TryGetValue(name, out var old) && Row(old) == Row(r)) continue;
                if (old is not null) Handled(ft, old);
                Handled(ft, r);
                if (S(r, "Type") is not ("" or "Walking")) { No($"floor vibration set {name} of the type {S(r, "Type")}: SAP2000 has only Walking"); continue; }
                Do($"floor vibration set {name}", e => e.SetFloorVibrationSet(name, S(r, "Ejoint"), S(r, "Rjoint"), S(r, "Function"), S(r, "ModalCase"), D(r, "Damping"), D(r, "LastFreq")));
            }
            var (hadR, hasR) = (T(was, rt).FirstOrDefault(), T(now, rt).FirstOrDefault());
            if (Row(hadR ?? []) != Row(hasR ?? []))
            {
                if (hadR is not null) Handled(rt, hadR);
                if (hasR is not null) Handled(rt, hasR);
                var r = hasR ?? [];
                var level = S(r, "CalcMethod") is "" or "Exact" ? 0 : D(r, "CalcMethod");
                if (level != Math.Floor(level) || level < 0) No($"a moving load refinement level of {S(r, "CalcMethod")}");
                else Do("Moving Load Case Results Saved", e => e.SetMovingResultsSaved(S(r, "SectCut") == "Yes", (int)level, S(r, "Displs") is { Length: > 0 } g ? g : "ALL", S(r, "Correspond") == "Yes", S(r, "NegLoadsOK") == "Yes", r));
            }
        }

        // The auto seismic codes, after the patterns, constraints and functions their rows name.
        SeismicRows(was, now, Handled, Do, No);
        WindRows(was, now, Handled, Do, No);

        // Every other difference is named.
        bool Owned(Dictionary<string, string> r) => r.Any(kv => owned.Contains((kv.Key, kv.Value)) && (kv.Key != "Area" || !(r.ContainsKey("SectionName") || r.ContainsKey("RebarID")))); // a section's area is no area's name
        foreach (var t in was.Keys.Union(now.Keys).Where(t => !Covered.Contains(t)))
        {
            var (gone, added) = Diff(T(was, t), T(now, t));
            foreach (var r in gone.Concat(added)) if (Owned(r)) Handled(t, r);
            // A new frame meshed another way than SAP2000's new ones, or a new section with a notional size of its own, is given it once it is in the
            // file: a footing drawn has four such frames of a new section, and could not be saved (2026-12-31).
            if (t.ToUpperInvariant() is "FRAME AUTO MESH ASSIGNMENTS" or "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT" && added.Where(Owned).ToList() is { Count: > 0 } own) plan.Add(($"what is new in {t.ToLowerInvariant()}", e => e.GiveRows(t, own)));
        }
        // Steel, concrete, aluminum and cold formed design overwrites changed: a row left to the program altogether says nothing, so each frame's is set by its own step.
        foreach (var overwrites in was.Keys.Union(now.Keys, StringComparer.OrdinalIgnoreCase).Where(k => k.StartsWith("OVERWRITES - ", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (SapDesign.Of(overwrites) is not var (kind, code) || kind is "Concrete Shell") continue;
            // Only the table of the model's own code takes effect in the program; a row of another code's is named below.
            if (T(now, "PROGRAM CONTROL").FirstOrDefault() is { } control && S(control, kind switch { "Steel" => "SteelCode", "Concrete" => "ConcCode", "Aluminum" => "AlumCode", _ => "ColdCode" }) is { Length: > 0 } own && !SapDesign.TableCode(kind, own).Equals(code, StringComparison.OrdinalIgnoreCase)) continue;
            var had = ByKey(was, overwrites, "Frame");
            var designed = ByKey(was, "FRAME DESIGN PROCEDURES", "Frame");
            if (kind == "Concrete")
                foreach (var r in T(now, "FRAME DESIGN PROCEDURES").Where(r => S(r, "DesignProc") == "No Design"))
                    if (S(r, "Frame") is var frame && had.TryGetValue(frame, out var gone) && designed.TryGetValue(frame, out var wasSo) && S(wasSo, "DesignProc") != "No Design")
                    {
                        Handled(overwrites, gone);
                        Do($"frame {frame}'s concrete design overwrites taken off, as it has no design", e => e.RemoveConcreteOverwrite(frame));
                    }
            // Overwrites reset (SAP2000's Reset All Overwrites) leave the frame with no row at all until its design is asked for again (REF9's O2-6, 2027-01-01).
            if (kind == "Concrete")
                foreach (var (frame, gone) in had.Where(h => !ByKey(now, overwrites, "Frame").ContainsKey(h.Key) && ByKey(now, "CONNECTIVITY - FRAME", "Frame").ContainsKey(h.Key)
                    && designed.TryGetValue(h.Key, out var still) && S(still, "DesignProc") != "No Design" && !T(now, "FRAME DESIGN PROCEDURES").Any(p => S(p, "Frame") == h.Key && S(p, "DesignProc") == "No Design")))
                {
                    Handled(overwrites, gone);
                    Do($"frame {frame}'s concrete design overwrites reset", e => e.RemoveConcreteOverwrite(frame));
                }
            foreach (var (frame, r) in ByKey(now, overwrites, "Frame"))
            {
                var old = had.GetValueOrDefault(frame);
                if (old is not null && Row(old) == Row(r) || old is null && (Plain(overwrites, r) || Owned(r))) continue;
                Handled(overwrites, r); if (old is not null) Handled(overwrites, old);
                static bool Free(string v) => v.Length == 0 || v == "0" || v.StartsWith("Prog", StringComparison.OrdinalIgnoreCase);
                var set = r.Where(kv => kv.Key is not ("Frame" or "GUID") && Value(old is null ? "" : S(old, kv.Key)) != Value(kv.Value) && !(Free(Value(old is null ? "" : S(old, kv.Key))) && Free(Value(kv.Value)))).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
                if (set.Count == 0) continue;
                Do($"frame {frame}'s {kind.ToLowerInvariant()} design overwrites: {string.Join(", ", set.Select(kv => $"{kv.Key} {kv.Value}"))}", e => e.SetFrameOverwrites(kind, frame, set));
            }
        }
        // The analysis options are one record, and some SAP2000 shows only where they are in use, so a new one is in no row of the file's (2026-12-31:
        // the parallel cores and the hinges' damping were left out without a word).
        if (T(was, "ANALYSIS OPTIONS") is [var ranWith] && T(now, "ANALYSIS OPTIONS") is [var wanted]
            && ranWith.Keys.Union(wanted.Keys, StringComparer.OrdinalIgnoreCase).Where(k => k != "GUID" && Value(S(ranWith, k)) != Value(S(wanted, k))).ToDictionary(k => k, k => S(wanted, k)) is { Count: > 0 } runOptions)
        {
            Handled("ANALYSIS OPTIONS", ranWith); Handled("ANALYSIS OPTIONS", wanted);
            Do($"analysis options: {string.Join(", ", runOptions.Select(k => $"{k.Key} {(k.Value.Length > 0 ? k.Value : "Program Default")}"))}", e => e.SetAnalysisOptions(runOptions));
        }
        // Whether SAP2000 makes the combinations itself, for a design the file has no such options of.
        const string automatic = "AUTO COMBINATION OPTION DATA 01 - GENERAL";
        foreach (var r in T(now, automatic).Where(r => !T(was, automatic).Exists(o => Value(S(o, "DesignType")) == Value(S(r, "DesignType")))))
        {
            Handled(automatic, r);
            Do($"automatic {S(r, "DesignType")} design combinations: {S(r, "AutoGen")}", e => e.SetAutomaticCombinations(S(r, "DesignType"), !S(r, "AutoGen").Equals("No", StringComparison.OrdinalIgnoreCase)));
        }
        // A row left over in the file with one of the same name in the Engine: its fields changed in place.
        foreach (var t in was.Keys.Intersect(now.Keys, StringComparer.OrdinalIgnoreCase).Where(t => !Covered.Contains(t)).ToList())
        {
            var (gone, added) = Diff(T(was, t), T(now, t));
            gone.RemoveAll(r => handled.Contains(t + "|" + Row(r)) || Plain(t, r) || Untouched(t, r)); added.RemoveAll(r => handled.Contains(t + "|" + Row(r)) || Plain(t, r));
            if (gone.Count == 0 || gone.Count != added.Count || gone.Count > 60) continue;
            foreach (var old in gone)
            {
                // The same first field, and among rows of it the one with the most fields alike (a function's points).
                var id = old.Keys.FirstOrDefault(k => k != "GUID" && S(old, k).Length > 0);
                var r = added.Where(x => gone.Count == 1 || id is not null && S(x, id) == S(old, id)).MaxBy(x => old.Count(k => S(x, k.Key) == k.Value));
                if (r is null) continue;
                added.Remove(r); Handled(t, old); Handled(t, r);
                Change(t, old, r, $"{t[..1]}{t[1..].ToLowerInvariant()} {(id is null ? "" : S(old, id))}".TrimEnd());
            }
        }
        foreach (var d in Differences(was, now))
        {
            var rest = d.Split(": ", 2)[1];
            var table = rest.Split(": ", 2)[0];
            if (handled.Contains(table + "|" + rest.Split(": ", 2)[1])) continue;
            if (Covered.Contains(table) && table is "FRAME LOADS - DISTRIBUTED" or "AREA LOADS - UNIFORM" or "COMBINATION DEFINITIONS") continue;
            refused.Add(d.Replace("only in the Engine: ", "the Engine's row ").Replace("only in the file: ", "the file's row ") + " is not written into the .SDB yet");
            if (refused.Count > 20) break;
        }
        // A staged case can add or load a link drawn in the same save, so new links and their properties go in before it.
        if (plan.FindIndex(x => x.Item1.Contains("StagedConst load case", StringComparison.OrdinalIgnoreCase)) is >= 0 and var staged)
        {
            static bool Link(string what) => what.StartsWith("add link ", StringComparison.Ordinal) || what.StartsWith("add ", StringComparison.Ordinal) && what.Contains(" link property ", StringComparison.Ordinal);
            var links = plan.Skip(staged).Where(x => Link(x.Item1)).ToList();
            plan = [.. plan.Take(staged), .. links, .. plan.Skip(staged).Where(x => !Link(x.Item1))];
        }
        plan.InsertRange(0, renames.Concat(materials).Concat(sections));
        plan.AddRange(deletes);
        plan.AddRange(goneSystems);
        return plan;
    }

    /// <summary>SAP2000's own objects the Engine makes but whose .SDB records no SAP2000 26.3 save has shown yet, with the
    /// menu that draws them: Define > Bridge Loads > Lanes (define_lane) wrote rows the .SDB writer has no records for, and the save named each row (every-command test on P01
    /// and Model-B, 2026-12-06). Until a save of SAP2000's own shows them, each is refused by its name and menu.</summary>
    /// Lanes were the first here; they are written since sap-kinds-am L01/L02 (PR 686, SdbEdits.AddLane), and left in this
    /// list they were refused after being written (define_lane on P01 and Model-B, 0.4.113 SAP2000 report bug 11, Ehab
    /// 2026-12-07), so the list is empty until another such object comes.
    /// Frame hinge properties and frequency dependent link properties have no save yet (define_table_rows CPM-FH1 and
    /// CPM-FD1 on P01 and Model-B, 0.4.113 SAP2000 report bug 2): each is refused once by its name, not row by row. The
    /// tables are given by the start of their names.
    public static readonly (string What, string Menu, string Key, string[] Tables)[] UncapturedObjects =
    [
        ("frame hinge property", "Define > Section Properties > Hinge Properties", "HingeName", ["HINGES DEF "]),
        ("frequency dependent link property", "Define > Section Properties > Frequency Dependent Links", "Link", ["LINK FREQUENCY DEPENDENT PROPERTIES"]),
        // Ground displacements and frame gravity loads were here until the P1 save (2026-12-14) showed their records.
    ];

    /// <summary>A hinge's hysteresis tables and their fields, in the order the file keeps the values.</summary>
    static readonly string[] HysteresisTables = ["HINGES DEF 15 - HYSTERESIS PARAMETERS - CONCRETE", "HINGES DEF 16 - HYSTERESIS PARAMETERS - BRB HARDENING", "HINGES DEF 17 - HYSTERESIS PARAMETERS - DEGRADING"],
        PivotFields = ["PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta"],
        BrbFields = ["TensHardFac", "TensMaxPDef", "TensAccPDef", "TensProAcc", "CompHardFac", "CompMaxPDef", "CompAccPDef", "CompProAcc"],
        DegradingFields = ["Tensf0", "Tensf1", "Tensf2", "Tensx1", "Tensx2", "TensADWtFac", "Compf0", "Compf1", "Compf2", "Compx1", "Compx2", "CompADWtFac"];

    /// <summary>The rows of a Moment M3 hinge as SAP2000 exports them (P9's CPM-H9, pc-captures/sap-forms, 2026-12-14; S14a, S14b
    /// and S10's FH7, 2026-12-22), in SAP2000's words; the overview row is the Engine's own (SAP2000 exports none).</summary>
    public static (string Table, (string Key, string Value)[][] Rows)[] HingeM3Rows(SdbEdits.HingeM3 h)
    {
        static string N(double v) => E2k.E2kText.Number(v + 0.0);
        List<(string, string)> general = [("DOFType", h.DofType), ("Symmetric", h.Symmetric ? "Yes" : "No"), ("BeyondE", h.Extrapolated ? "Extrapolated" : "To Zero"), ("FDType", h.Curvature ? "Moment-Curve" : h.ByForce ? "Force-Displ" : "Moment-Rot"),
            ("UseYldForce", h.YieldForce ? "Yes" : "No"), ("UseYldDispl", h.YieldDispl ? "Yes" : "No")];
        if (!h.YieldForce) { general.Add((h.ByForce ? "FDPosForSF" : h.Curvature ? "MCPosMoSF" : "MRPosMoSF", N(h.ForceSF))); general.Add((h.ByForce ? "FDNegForSF" : h.Curvature ? "MCNegMoSF" : "MRNegMoSF", N(h.NegForceSF ?? h.ForceSF))); }
        // A curvature's scale factor has a word of its own (X3b, 2026-12-22).
        var turn = h.Curvature ? "MC" : h.ByForce ? "FD" : "MR";
        var by = h.Curvature ? "CuSF" : h.ByForce ? "DisSF" : "RoSF";
        if (!h.YieldDispl) { general.Add(($"{turn}Pos{by}", N(h.DisplSF))); general.Add(($"{turn}Neg{by}", N(h.NegDisplSF ?? h.DisplSF))); }
        general.AddRange([("LengthType", h.Relative ? "Relative" : "Absolute"), (h.Relative ? "SSRelLen" : "SSAbsLen", N(h.Length)), ("HysType", SdbEdits.Hystereses[h.Hysteresis])]);
        var own = new List<(string, (string, string)[][])>();
        static string Same(bool same) => same ? "Yes" : "No";
        switch (h.Hysteresis)
        {
            case 3: general.AddRange(PivotFields.Select((f, i) => (f, N(h.Pivot[i])))); break;
            case 4: own.Add((HysteresisTables[0], [[("EnrgyDegFac", N(h.Concrete))]])); break;
            case 5: own.Add((HysteresisTables[1], [[("IsSymmetric", Same(h.BrbSymmetric)), .. BrbFields.Take(h.BrbSymmetric ? 4 : 8).Select((f, i) => (f, N(h.Brb[i])))]])); break;
            case 6: own.Add((HysteresisTables[2], [[("IsSymmetric", Same(h.DegradingSymmetric)), .. DegradingFields.Take(h.DegradingSymmetric ? 6 : 12).Select((f, i) => (f, N(h.Degrading[i]))), ("StiffWtFac", N(h.DegradingStiffness)), ("LrgSmlWtFac", N(h.DegradingLargerSmaller))]])); break;
        }
        return [
            ("HINGES DEF 01 - OVERVIEW", [[("AssignHinge", "No"), ("DOFType", h.DofType), ("Behavior", "Deformation Controlled")]]),
            ("HINGES DEF 02 - NONINTERACTING - DEFORM CONTROL - GENERAL", [[.. general]]),
            ("HINGES DEF 03 - NONINTERACTING - DEFORM CONTROL - FORCE-DEFORM", [.. HingePoints.Select((p, i) => new[] { ("DOFType", h.DofType), ("FDPoint", p), ("Force", N(h.Force[i])), ("Displ", N(h.Displ[i])) })]),
            ("HINGES DEF 04 - NONINTERACTING - DEFORM CONTROL - ACCEPTANCE", [.. HingeLimits.Select((p, i) => new[] { ("DOFType", h.DofType), ("ACPoint", p), ("ACPos", N(h.Positive[i])), ("ACNeg", N(h.Negative[i])) })]),
            .. own,
        ];
    }

    static readonly string[] HingePoints = ["-E", "-D", "-C", "-B", "A", "B", "C", "D", "E"], HingeLimits = ["IO", "LS", "CP"];

    /// <summary>SAP2000's default Moment M3 hinge: its Steel values (P9's CPM-H9).</summary>
    public static readonly SdbEdits.HingeM3 DefaultHingeM3 = new(true, true, true, 1, 1, false, 1,
        [-0.2, -0.2, -1.25, -1, 0, 1, 1.25, 0.2, 0.2], [-8, -6, -6, 0, 0, 0, 6, 6, 8], [2, 4, 6], [-2, -4, -6]);

    /// <summary>The rows of <see cref="DefaultHingeM3"/>.</summary>
    public static readonly (string Table, (string Key, string Value)[][] Rows)[] DefaultHingeM3Rows = HingeM3Rows(DefaultHingeM3);

    /// <summary>A material whose temperatures changed has its rows of the coupled model (03J), the damping (06) and the
    /// acceptance criteria (09) once per temperature too, each a copy of the first one, as SAP2000 repeats the whole block
    /// (DB-TD-ST, 2026-12-23); the coupled yield stress is that temperature's expected Fy. Made plain again, one row stays.</summary>
    static void RowsPerTemperature(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        static List<Dictionary<string, string>> T(Dictionary<string, List<Dictionary<string, string>>> t, string table) => t.GetValueOrDefault(table) ?? [];
        const string general = "MATERIAL PROPERTIES 01 - GENERAL", coupled = "MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA";
        string[] repeated = ["MATERIAL PROPERTIES 06 - DAMPING PARAMETERS", "MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA"];
        static List<Dictionary<string, string>> Of(Dictionary<string, List<Dictionary<string, string>>> t, string table, string material) => T(t, table).Where(r => S(r, "Material") == material).ToList();
        static List<double> Temps(Dictionary<string, List<Dictionary<string, string>>> t, string material) => Of(t, "MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES", material).Select(r => D(r, "Temp")).ToList();
        void Put(string table, string material, List<Dictionary<string, string>> rows)
        {
            var list = now[table];
            var at = list.FindIndex(r => S(r, "Material") == material);
            list.RemoveAll(r => S(r, "Material") == material);
            list.InsertRange(at, rows);
        }
        foreach (var r in T(now, general).ToList())
        {
            var name = S(r, "Material");
            var on = Yes(r, "TempDepend");
            if (T(was, general).Find(x => S(x, "Material") == name) is not { } old || !on && !Yes(old, "TempDepend")) continue;
            if (!on)
            {
                // The rows of tables 02 and 03 kept with a Temp go; the mass stays the file's while the weight does.
                foreach (var table in now.Keys.Where(k => k.StartsWith("MATERIAL PROPERTIES 02", StringComparison.OrdinalIgnoreCase) || k.StartsWith("MATERIAL PROPERTIES 03", StringComparison.OrdinalIgnoreCase)).ToList())
                    if (Of(now, table, name) is { Count: > 1 } own && own.Exists(x => !x.ContainsKey("Temp"))) Put(table, name, [own.First(x => !x.ContainsKey("Temp"))]);
                if (Of(now, "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", name) is [var plain] && Of(was, "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", name) is [var first, ..]
                    && Math.Abs(D(plain, "UnitWeight") - D(first, "UnitWeight")) <= 1e-9 * Math.Abs(D(first, "UnitWeight"))) plain["UnitMass"] = S(first, "UnitMass");
                now.GetValueOrDefault("MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES")?.RemoveAll(x => S(x, "Material") == name);
            }
            var temps = on ? Temps(now, name) : [];
            if (on && Yes(old, "TempDepend") && temps.SequenceEqual(Temps(was, name)) && Of(now, coupled, name).Count == 0) continue;
            foreach (var table in repeated)
                if (Of(now, table, name) is [var first, ..] rows && !(on && rows.Count == temps.Count && rows.Select(x => D(x, "Temp")).SequenceEqual(temps)))
                {
                    var one = first.Where(kv => kv.Key != "Temp").ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
                    Put(table, name, on ? [.. temps.Select(t => rows.Find(x => x.ContainsKey("Temp") && D(x, "Temp") == t) ?? new Dictionary<string, string>(one, StringComparer.OrdinalIgnoreCase) { ["Temp"] = N(t) })] : [one]);
                }
            if (Of(now, coupled, name) is [var yields, ..])
            {
                var strengths = now.Where(kv => kv.Key.StartsWith("MATERIAL PROPERTIES 03", StringComparison.OrdinalIgnoreCase) && kv.Key != coupled).SelectMany(kv => kv.Value).Where(x => S(x, "Material") == name && S(x, "EffFy").Length > 0).ToList();
                if (strengths.Count == Math.Max(1, temps.Count))
                    Put(coupled, name, [.. strengths.Select(x => new Dictionary<string, string>(yields, StringComparer.OrdinalIgnoreCase) { ["YieldStress"] = S(x, "EffFy") })]);
            }
        }
    }

    /// <summary>A new hinge the Engine gives in some of its tables only (define_table_rows one table at a time, every-command
    /// rerun 2026-12-15), with SAP2000's Steel defaults in those, is SAP2000's default Moment M3 hinge in the others too, as
    /// SAP2000 makes a new hinge: the Engine's model gets those rows, so the file read back and the next save agree with
    /// it. True when a row was added.</summary>
    static bool HingeDefaults(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, StructuralModel target)
    {
        static IEnumerable<string> Names(Dictionary<string, List<Dictionary<string, string>>> t) => t.Where(kv => kv.Key.StartsWith("HINGES DEF ", StringComparison.OrdinalIgnoreCase))
            .SelectMany(kv => kv.Value.Select(r => S(r, "HingeName"))).Where(n => n.Length > 0);
        var added = false;
        // A table's rows of a hinge as one text, to see whether they are already the ones wanted.
        static string All(IEnumerable<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(Row));
        foreach (var hinge in Names(now).Distinct().ToList())
        {
            var (before, after) = (HingeRowsOf(was, hinge), HingeRowsOf(now, hinge));
            if (before.Count == after.Count && before.All(x => after.Any(y => y.Table == x.Table && All(y.Rows) == All(x.Rows)))) continue;
            var whole = HingeM3Of(now, hinge) is { } m3 ? HingeM3Rows(m3)
                : HingeKindOf(now, hinge, whole: false)?.Tables.Select(t => (t.Table, Rows: t.Rows.Select(r => SdbEdits.HingeKind.Fields(r).ToArray()).ToArray())).ToArray()
                ?? SdbEdits.WholeHinge(HingeRowsFor(now, hinge))?.Tables.Select(t => (t.Table, Rows: t.Rows.Select(r => r.ToArray()).ToArray())).ToArray();
            if (whole is null) continue;
            // The overview row the hinge form gives (AssignHinge, type, behaviour) says nothing the type's own tables do not, and a
            // .SDB read back gives none for these types (S10), so it is not kept beside them.
            if (HingeM3Of(now, hinge) is null && after.FirstOrDefault(x => x.Table.StartsWith("HINGES DEF 01", StringComparison.Ordinal)) is { Table: { } overview })
            {
                DefineTables.Set(target, overview, hinge, []);
                added = true;
            }
            // A hinge made another type lets go of the tables that type has not got.
            foreach (var (table, _) in after)
                if (!whole.Any(w => w.Table.Equals(table, StringComparison.OrdinalIgnoreCase))) { DefineTables.Set(target, table, hinge, []); added = true; }
            foreach (var (table, rows) in whole)
            {
                // Every table SAP2000 has for the hinge, and each row with the fields the file gives back (AssignHinge, DOFType).
                var want = rows.Select(r =>
                {
                    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["HingeName"] = hinge };
                    if (HingeM3Of(now, hinge) is not null) d["AssignHinge"] = "No";
                    foreach (var (k, v) in r) d[k] = v;
                    return d;
                }).ToList();
                if (after.Any(x => x.Table == table && All(x.Rows) == All(want))) continue;
                DefineTables.Set(target, table, hinge, want);
                added = true;
            }
        }
        return added;
    }

    static bool SameValue(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase)
        || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) < 1e-9;

    static List<(string Table, List<Dictionary<string, string>> Rows)> HingeRowsOf(Dictionary<string, List<Dictionary<string, string>>> t, string hinge) =>
        [.. t.Where(kv => kv.Key.StartsWith("HINGES DEF ", StringComparison.OrdinalIgnoreCase)).Select(kv => (kv.Key.ToUpperInvariant(), kv.Value.Where(r => S(r, "HingeName") == hinge).ToList())).Where(x => x.Item2.Count > 0)];

    /// <summary>The Moment M3 hinge that the rows of a hinge say, a table it has no rows in taken as SAP2000's defaults; null when
    /// they say anything the saves did not show (another type, beyond E extrapolated, different scale factors a side...).</summary>
    static SdbEdits.HingeM3? HingeM3Of(Dictionary<string, List<Dictionary<string, string>>> t, string hinge)
    {
        var h = DefaultHingeM3 with { Force = [.. DefaultHingeM3.Force], Displ = [.. DefaultHingeM3.Displ], Positive = [.. DefaultHingeM3.Positive], Negative = [.. DefaultHingeM3.Negative] };
        // One of the six directions, the same in each row (Z1, 2026-12-23); without its word, SAP2000's Moment M3.
        var said = HingeRowsOf(t, hinge).SelectMany(x => x.Rows).Select(r => S(r, "DOFType")).Where(w => w.Length > 0).Distinct().ToList();
        var dof = said.Count == 0 ? "Moment M3" : said[0];
        if (said.Count > 1 || Array.IndexOf(SdbEdits.HingeDirections, dof) is not (> 0 and var direction)) return null;
        h = h with { Direction = direction };
        static bool Num(Dictionary<string, string> r, string k, ref double v) => S(r, k).Length == 0 || double.TryParse(S(r, k), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        // Each field of a row is one this reads, or empty.
        static bool Only(Dictionary<string, string> r, params string[] keys) => S(r, "AssignHinge") is "" or "No"
            && r.All(kv => kv.Value.Length == 0 || kv.Key is "HingeName" or "DOFType" or "AssignHinge" || keys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase));
        static bool Word(Dictionary<string, string> r, string k, string only) => S(r, k).Length == 0 || S(r, k).Equals(only, StringComparison.OrdinalIgnoreCase);
        static bool Flag(Dictionary<string, string> r, string k, bool d) => S(r, k).Length == 0 ? d : Yes(r, k);
        foreach (var (table, rows) in HingeRowsOf(t, hinge))
            switch (table[..13])
            {
                case "HINGES DEF 01":
                    if (rows.Count != 1 || !Only(rows[0], "Behavior") || !Word(rows[0], "Behavior", "Deformation Controlled")) return null;
                    break;
                case "HINGES DEF 02":
                {
                    var r = rows[0];
                    if (rows.Count != 1 || !Only(r, "PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta", "Symmetric", "BeyondE", "FDType", "UseYldForce", "UseYldDispl", "MRPosMoSF", "MRNegMoSF", "MRPosRoSF", "MRNegRoSF", "FDPosForSF", "FDNegForSF", "FDPosDisSF", "FDNegDisSF", "MCPosCuSF", "MCNegCuSF", "LengthType", "SSAbsLen", "SSRelLen", "HysType", "MCPosMoSF", "MCNegMoSF")
                        || !Word(r, "BeyondE", "To Zero") && !Word(r, "BeyondE", "Extrapolated") || !Word(r, "FDType", h.ByForce ? "Force-Displ" : "Moment-Rot") && (h.ByForce || !Word(r, "FDType", "Moment-Curve"))
                        || S(r, "HysType").Length > 0 && !SdbEdits.Hystereses.Contains(S(r, "HysType"), StringComparer.OrdinalIgnoreCase) || S(r, "LengthType") is not ("" or "Absolute" or "Relative")) return null;
                    var pivot = (double[])h.Pivot.Clone();
                    for (var i = 0; i < 5; i++) if (!Num(r, PivotFields[i], ref pivot[i])) return null;
                    double mp = 1, mn = 1, rp = 1, rn = 1;
                    var relative = S(r, "LengthType") == "Relative";
                    var length = relative ? 0.1 : 1.0;
                    var curved = S(r, "FDType") == "Moment-Curve";
                    if (!Num(r, h.ByForce ? "FDPosForSF" : curved ? "MCPosMoSF" : "MRPosMoSF", ref mp) || !Num(r, h.ByForce ? "FDNegForSF" : curved ? "MCNegMoSF" : "MRNegMoSF", ref mn) || !Num(r, curved ? "MCPosCuSF" : h.ByForce ? "FDPosDisSF" : "MRPosRoSF", ref rp) || !Num(r, curved ? "MCNegCuSF" : h.ByForce ? "FDNegDisSF" : "MRNegRoSF", ref rn) || !Num(r, relative ? "SSRelLen" : "SSAbsLen", ref length)) return null;
                    var (yf, yd) = (Flag(r, "UseYldForce", true), Flag(r, "UseYldDispl", true));
                    if (Flag(r, "Symmetric", true)) (mn, rn) = (mp, rp); // made symmetric: its negative side is its positive one's
                    h = h with { Symmetric = Flag(r, "Symmetric", true), YieldForce = yf, YieldDispl = yd, ForceSF = yf ? 1 : mp, DisplSF = yd ? 1 : rp, Relative = relative, Length = length,
                        Extrapolated = S(r, "BeyondE") == "Extrapolated", Hysteresis = Math.Max(0, Array.FindIndex(SdbEdits.Hystereses, w => w.Equals(S(r, "HysType"), StringComparison.OrdinalIgnoreCase))), Pivot = pivot, Curvature = curved,
                        NegForceSF = yf || mp == mn ? null : mn, NegDisplSF = yd || rp == rn ? null : rn };
                    break;
                }
                case "HINGES DEF 03":
                    // A symmetric hinge may be given by its positive side only, as older SAP2000 exports it: checked with the rest below.
                    foreach (var r in rows)
                    {
                        var p = Array.IndexOf(HingePoints, S(r, "FDPoint").ToUpperInvariant());
                        if (p < 0 || !Only(r, "FDPoint", "Force", "Displ") || !Num(r, "Force", ref h.Force[p]) || !Num(r, "Displ", ref h.Displ[p])) return null;
                    }
                    if (rows.Select(r => S(r, "FDPoint")).Distinct().Count() != rows.Count || rows.Count is not (5 or 9)) return null;
                    if (rows.Count == 5) { if (rows.Any(r => S(r, "FDPoint").StartsWith('-'))) return null; for (var i = 0; i < 4; i++) (h.Force[i], h.Displ[i]) = (0.0 - h.Force[8 - i], 0.0 - h.Displ[8 - i]); }
                    break;
                case "HINGES DEF 04":
                    if (rows.Count != 3 || rows.Select(r => S(r, "ACPoint")).Distinct().Count() != 3) return null;
                    foreach (var r in rows)
                    {
                        var p = Array.IndexOf(HingeLimits, S(r, "ACPoint").ToUpperInvariant());
                        if (p < 0 || !Only(r, "ACPoint", "ACPos", "ACNeg") || !Num(r, "ACPos", ref h.Positive[p])) return null;
                        h.Negative[p] = 0.0 - h.Positive[p];
                        if (!Num(r, "ACNeg", ref h.Negative[p])) return null;
                    }
                    break;
                case "HINGES DEF 15":
                {
                    var factor = h.Concrete;
                    if (rows.Count != 1 || !Only(rows[0], "EnrgyDegFac") || !Num(rows[0], "EnrgyDegFac", ref factor)) return null;
                    h = h with { Concrete = factor };
                    break;
                }
                case "HINGES DEF 16":
                case "HINGES DEF 17":
                {
                    // The compression side of one that is the same both ways is its tension side.
                    // SAP2000 writes TensMaxPdef in one place and TensMaxPDef in another (HH1, 2027-01-02).
                    var brb = table[12] == '6';
                    var (r, fields, v, same) = (new Dictionary<string, string>(rows[0], StringComparer.OrdinalIgnoreCase), brb ? BrbFields : DegradingFields, (double[])(brb ? h.Brb : h.Degrading).Clone(), Flag(rows[0], "IsSymmetric", true));
                    double stiffness = h.DegradingStiffness, sizes = h.DegradingLargerSmaller;
                    if (rows.Count != 1 || !Only(r, [.. fields, "IsSymmetric", .. brb ? Array.Empty<string>() : ["StiffWtFac", "LrgSmlWtFac"]]) || !Num(r, "StiffWtFac", ref stiffness) || !Num(r, "LrgSmlWtFac", ref sizes)) return null;
                    var half = fields.Length / 2;
                    for (var i = 0; i < fields.Length; i++) if (same && i >= half) v[i] = v[i - half]; else if (!Num(r, fields[i], ref v[i])) return null;
                    h = brb ? h with { Brb = v, BrbSymmetric = same } : h with { Degrading = v, DegradingSymmetric = same, DegradingStiffness = stiffness, DegradingLargerSmaller = sizes };
                    break;
                }
                default: return null;
            }
        // Values of a type it has not are SAP2000's own again.
        return h with { Pivot = h.Hysteresis == 3 ? h.Pivot : DefaultHingeM3.Pivot, Concrete = h.Hysteresis == 4 ? h.Concrete : 0, Brb = h.Hysteresis == 5 ? h.Brb : DefaultHingeM3.Brb, BrbSymmetric = h.Hysteresis != 5 || h.BrbSymmetric,
            Degrading = h.Hysteresis == 6 ? h.Degrading : DefaultHingeM3.Degrading, DegradingSymmetric = h.Hysteresis != 6 || h.DegradingSymmetric, DegradingStiffness = h.Hysteresis == 6 ? h.DegradingStiffness : 0, DegradingLargerSmaller = h.Hysteresis == 6 ? h.DegradingLargerSmaller : 0 };
    }

    /// <summary>A hinge's rows, in SAP2000's words, for the kinds <see cref="SdbEdits.PutHingeRows"/> writes.</summary>
    static SdbEdits.HingeRows HingeRowsFor(Dictionary<string, List<Dictionary<string, string>>> t, string hinge)
    {
        var own = new SdbEdits.HingeRows([.. HingeRowsOf(t, hinge).Where(x => !x.Table.StartsWith("HINGES DEF 01", StringComparison.Ordinal)).Select(x => (x.Table, x.Rows.Select(r => r.Where(kv => kv.Key is not ("HingeName" or "AssignHinge") && kv.Value.Length > 0).Select(kv => (kv.Key, kv.Value)).ToList()).ToList()))]);
        // One made force controlled, or deformation controlled again, with rows of what it was still beside the new ones (line 951 of the full test of 0.5.3, 2027-01-02): the
        // overview says which it is now.
        if (HingeRowsOf(t, hinge).SelectMany(x => x.Rows).Select(r => S(r, "Behavior")).FirstOrDefault(b => b.Length > 0) is { } says)
        {
            var byForce = says.StartsWith("Force", StringComparison.OrdinalIgnoreCase);
            bool Force(string table) => table is SdbEdits.ForceAlone or SdbEdits.ForceInteracting;
            if (own.Tables.Exists(x => Force(x.Table) == byForce)) own.Tables.RemoveAll(x => Force(x.Table) != byForce && !x.Table.StartsWith("HINGES DEF 11", StringComparison.Ordinal) && !x.Table.StartsWith("HINGES DEF 12", StringComparison.Ordinal));
        }
        // A hinge made force controlled whose own table the form left empty: its overview names the type, and SAP2000's values for it are taken (full test of 0.5.3, 2027-01-02).
        if (!own.Tables.Exists(x => x.Table is SdbEdits.ForceAlone or SdbEdits.ForceInteracting) && HingeRowsOf(t, hinge).SelectMany(x => x.Rows).FirstOrDefault(r => S(r, "Behavior").StartsWith("Force", StringComparison.OrdinalIgnoreCase)) is { } overview)
        {
            own.Tables.Clear();
            own.Tables.Add((S(overview, "DOFType").StartsWith("Interacting", StringComparison.OrdinalIgnoreCase) ? SdbEdits.ForceInteracting : SdbEdits.ForceAlone, [[("DOFType", S(overview, "DOFType"))]]));
        }
        return own;
    }

    /// <summary>The one of S10's hinge types (<see cref="SdbEdits.HingeKinds"/>) whose rows a hinge's are, in all of its tables or,
    /// when not whole, in those it has; null when a value is another or more than one type fits.</summary>
    static SdbEdits.HingeKind? HingeKindOf(Dictionary<string, List<Dictionary<string, string>>> t, string hinge, bool whole)
    {
        var mine = HingeRowsOf(t, hinge).Where(x => !x.Table.StartsWith("HINGES DEF 01", StringComparison.Ordinal)).ToList();
        bool Fits(SdbEdits.HingeKind kind) => mine.Count > 0 && (!whole || mine.Count == kind.Tables.Length) && mine.All(x =>
            kind.Tables.FirstOrDefault(k => k.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase)).Rows is { } want && want.Length == x.Rows.Count && want.Select((row, i) => (Row: SdbEdits.HingeKind.Fields(row), i)).All(w =>
                x.Rows[w.i].All(kv => kv.Value.Length == 0 || kv.Key == "HingeName" || kv.Key == "AssignHinge" && kv.Value == "No" || w.Row.Any(f => f.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase) && SameValue(f.Value, kv.Value)))
                && w.Row.All(f => S(x.Rows[w.i], f.Key).Length > 0)));
        var fits = SdbEdits.HingeKinds.Where(Fits).ToList();
        return fits.Count == 1 ? fits[0] : null;
    }

    /// <summary>Each object of <see cref="UncapturedObjects"/> that differs between the file's tables and the Engine's: the
    /// refusal that names it, and its rows (both sides) so the comparison does not name them again.</summary>
    public static List<(string What, List<(string Table, Dictionary<string, string> Row)> Rows)> Uncaptured(
        Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var list = new List<(string, List<(string, Dictionary<string, string>)>)>();
        foreach (var (what, menu, key, tables) in UncapturedObjects)
        {
            var changed = new SortedDictionary<string, List<(string, Dictionary<string, string>)>>(StringComparer.Ordinal);
            foreach (var table in was.Keys.Union(now.Keys, StringComparer.OrdinalIgnoreCase).Where(t => tables.Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase))).Order(StringComparer.Ordinal))
            {
                var (gone, added) = Diff(was.GetValueOrDefault(table) ?? [], now.GetValueOrDefault(table) ?? []);
                foreach (var r in gone.Concat(added))
                {
                    var name = S(r, key);
                    if (!changed.TryGetValue(name, out var rows)) changed[name] = rows = [];
                    rows.Add((table, r));
                }
            }
            foreach (var (name, rows) in changed)
                list.Add(($"{what} {name} ({menu}: no SAP2000 26.3 save shows its .SDB records yet)", rows));
        }
        return list;
    }

    /// <summary>The kinds of SAP2000 object and definition a new one of which the Engine cannot write into an .SDB yet:
    /// the table that names them, its key field, what the refusal calls them, and the SAP2000 26.3 save that would show
    /// their records (every-command test 2026-12-06).</summary>
    public static readonly (string Table, string Key, string What, string Save)[] NotWrittenNew =
    [
        ("CONNECTIVITY - TENDON", "Tendon", "tendon", "a tendon drawn between two joints (Draw > Draw Tendon) on a copy of the model"),
        // A link drawn by draw_sap_object (0.4.113 SAP2000 report bugs 12, 13, Ehab 2026-12-07): written since P19a showed its
        // records (SdbEdits.AddLink); one the writer cannot build is refused by name where new links are planned.
        ("CONNECTIVITY - LINK", "Link", "link", "a link drawn between two joints (Draw > Draw 2 Joint Link) on a copy of the model"),
    ];

    /// <summary>Each new object or definition of the kinds above is refused by name; every row the Engine has for it (its
    /// connectivity, property and edge constraint assignments, tendon layout, cable modifiers...) is taken as named, so
    /// the refusal is one line per kind instead of one per row.</summary>
    /// <param name="done">Names already written or refused by name before (new tendons, sap-kinds-am T01, and new links, P19a), left out here.</param>
    public static void NewObjects(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        List<string> refused, Action<string, Dictionary<string, string>> handled, IReadOnlySet<string>? done = null)
    {
        foreach (var (table, key, what, save) in NotWrittenNew)
        {
            var had = (was.GetValueOrDefault(table) ?? []).Select(r => S(r, key)).ToHashSet(StringComparer.Ordinal);
            if (done is not null) had.UnionWith(done);
            var added = (now.GetValueOrDefault(table) ?? []).Select(r => S(r, key)).Where(n => n.Length > 0 && !had.Contains(n)).Distinct(StringComparer.Ordinal).ToList();
            if (added.Count == 0) continue;
            var names = added.ToHashSet(StringComparer.Ordinal);
            foreach (var (t, rows) in now)
                foreach (var r in rows)
                    if (r.TryGetValue(key, out var v) && names.Contains(v)) handled(t, r);
            refused.Add($"new {what}{(added.Count == 1 ? "" : "s")} {string.Join(", ", added.Take(10))}{(added.Count > 10 ? $" and {added.Count - 10} more" : "")} " +
                $"{(added.Count == 1 ? "is" : "are")} not written into the .SDB by the Engine yet: no SAP2000 save shows a new {what}'s records (needs a SAP2000 26.3 save of {save})");
        }
    }

    /// <summary>A tendon's segments after its start, as SdbEdits takes them; null when one is of a kind no save has shown
    /// (a circle) or a parabola lacks its middle or end point.</summary>
    static List<(long Type, double X, double Y, double Z)>? TendonPath(List<Dictionary<string, string>> segs)
    {
        if (segs.Count < 2 || !S(segs[0], "SegType").Equals("Start of Tendon", StringComparison.OrdinalIgnoreCase)) return null;
        var kinds = segs.Skip(1).Select(x => EdbTendonKind(S(x, "SegType"))).ToList();
        for (var k = 0; k < kinds.Count; k++)
        {
            if (kinds[k] == SdbEdits.TendonCircleMid && (k + 1 == kinds.Count || kinds[k + 1] != SdbEdits.TendonCircleEnd) || kinds[k] == SdbEdits.TendonCircleEnd && (k == 0 || kinds[k - 1] != SdbEdits.TendonCircleMid)) return null;
            if (kinds[k] <= 0 || kinds[k] == SdbEdits.TendonParabolaMid && (k + 1 == kinds.Count || kinds[k + 1] != SdbEdits.TendonParabolaEnd)
                || kinds[k] == SdbEdits.TendonParabolaEnd && (k == 0 || kinds[k - 1] != SdbEdits.TendonParabolaMid)) return null;
        }
        return segs.Skip(1).Select((x, k) => ((long)kinds[k], D(x, "XGlobal"), D(x, "YGlobal"), D(x, "ZGlobal"))).ToList();
    }

    /// <summary>The settings of the nonlinear static case SAP2000 26.3's Convert Combos to Nonlinear Cases makes (sap-kind-cd
    /// N02, N03): each row of the case that gives a field must give this value (the Engine's own rows give only some).</summary>
    static readonly Dictionary<string, Dictionary<string, string>> NonlinearDefaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LOAD CASE DEFINITIONS"] = new(StringComparer.OrdinalIgnoreCase) { ["Type"] = "NonStatic", ["InitialCond"] = "Zero", ["DesTypeOpt"] = "Prog Det", ["DesActOpt"] = "Prog Det", ["DesignAct"] = "Non-Composite", ["AutoType"] = "None", ["RunCase"] = "Yes" },
        ["CASE - STATIC 2 - NONLINEAR LOAD APPLICATION"] = new(StringComparer.OrdinalIgnoreCase) { ["LoadApp"] = "Full Load", ["MonitorDOF"] = "U1" },
        ["CASE - STATIC 4 - NONLINEAR PARAMETERS"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["GeoNonLin"] = "P-Delta", ["ResultsSave"] = "Final State", ["SolScheme"] = "Iterative Events", ["MaxTotal"] = "200", ["MaxNull"] = "50", ["EvLumpTol"] = "0.01", ["MaxEvPerStp"] = "24",
            ["MaxIterCS"] = "10", ["MaxIterNR"] = "40", ["ItConvTol"] = "0.0001", ["TFMaxIter"] = "10", ["TFTol"] = "0.01", ["TFAccelFact"] = "1", ["TFNoStop"] = "No",
        },
    };

    /// <summary>The stage, multi-step, steady state, power spectral density and proportional damping tables: every field stays, to be written or refused.</summary>
    static bool WholeCaseTable(string table) => new[] { StageTable, OperationTable, MultiStepTable, "CASE - STEADY STATE", "CASE - POWER SPECTRAL DENSITY", SdbEdits.FrequencyHistory }.Any(t => table.StartsWith(t, StringComparison.OrdinalIgnoreCase))
        // The columns a damping row has go by how it is given: a file with frequencies has none for periods or ratios (2026-12-23).
        || table.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase) && table.EndsWith("PROPORTIONAL DAMPING", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every row the tables give for a load case, by table.</summary>
    static List<(string Table, Dictionary<string, string> Row)> NonlinearRows(Dictionary<string, List<Dictionary<string, string>>> now, string name) =>
        now.Where(kv => kv.Key.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase) || kv.Key.Equals("LOAD CASE DEFINITIONS", StringComparison.OrdinalIgnoreCase))
            .SelectMany(kv => kv.Value.Where(r => S(r, "Case") == name).Select(r => (kv.Key, r))).ToList();

    /// <summary>The load patterns and factors of a new nonlinear static case whose rows hold nothing but load patterns and
    /// the Convert's own settings; null for anything else. The monitored joint is SAP2000's default (the first joint at
    /// the highest Z): a row that names another joint is refused when written.</summary>
    /// <summary>A frame temperature load's type and value.</summary>
    static (string Type, double Value) Temperature(Dictionary<string, string> r)
    {
        var type = S(r, "Type") is { Length: > 0 } t ? t : "Temperature";
        var at = Array.FindIndex(SdbEdits.TemperatureTypes, x => x.Equals(type, StringComparison.OrdinalIgnoreCase));
        return (type, D(r, SdbEdits.TemperatureFields[Math.Max(0, at)]));
    }

    /// <summary>The options of a combination beside its type and entries, on its first row.</summary>
    static readonly string[] ComboOptions = ["AutoDesign", "SteelDesign", "ConcDesign", "AlumDesign", "ColdDesign", "Notes"];

    /// <summary>The same option: a design's None and the automatic flag's No may be left out.</summary>
    static bool SameOption(string a, string b)
    {
        static string Said(string v) => v is "None" or "No" ? "" : v;
        return Said(a).Equals(Said(b), StringComparison.OrdinalIgnoreCase);
    }

    static List<(string Pattern, double Factor)>? NonlinearStatic(Dictionary<string, List<Dictionary<string, string>>> now, string name, out string? monitor)
    {
        monitor = null;
        var loads = new List<(string, double)>();
        foreach (var (table, r) in NonlinearRows(now, name))
        {
            if (table.Equals("CASE - STATIC 1 - LOAD ASSIGNMENTS", StringComparison.OrdinalIgnoreCase))
            {
                if (!S(r, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase)) return null;
                loads.Add((S(r, "LoadName"), D(r, "LoadSF")));
                continue;
            }
            if (!NonlinearDefaults.TryGetValue(table, out var want)) return null;
            foreach (var (k, v) in r)
            {
                if (k is "Case" or "GUID" or "DesignType" || v.Length == 0) continue;
                if (k == "MonitorJt" && table.StartsWith("CASE - STATIC 2", StringComparison.OrdinalIgnoreCase)) { monitor = v; continue; }
                if (!want.TryGetValue(k, out var w)) return null;
                var same = double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                    ? Math.Abs(x - y) <= 1e-12 * Math.Max(1, Math.Abs(y)) : v.Equals(w, StringComparison.OrdinalIgnoreCase);
                if (!same) return null;
            }
        }
        return loads.Count == 0 ? null : loads;
    }

    /// <summary>True when the file being written has a row with that key in that table now.</summary>
    static bool Has(SdbEdits e, string table, string key, string value) =>
        (CsiTableText.Parse(SdbModel.S2k(e.Model.Section(1), e.Model.File.Program, e.Model.File.Version).Text).GetValueOrDefault(table) ?? []).Any(r => S(r, key) == value);

    /// <summary>SAP2000's object names in number order where they are numbers.</summary>
    static readonly IComparer<string> Numeric = Comparer<string>.Create((a, b) =>
        long.TryParse(a, out var x) && long.TryParse(b, out var y) ? x.CompareTo(y) : string.CompareOrdinal(a, b));
}
