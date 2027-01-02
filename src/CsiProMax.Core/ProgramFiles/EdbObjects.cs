using System.Globalization;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Sections 3 and 4 of an .edb: the plan objects (point names, line and area bays) and the objects at each story
/// (joints, frames, shells) with their assignments and loads, written as the program's own text lines (Ahmed
/// 2026-12-04: the Engine works on the .edb itself, with no loss). Every rule was learnt by comparing the records of
/// Model-A (saved by 22.7), Model-C (19.1) and 2222 (23.2) with the text file the program wrote from the same file, and
/// with the program's own table dumps of the first two; a value whose field was not proven stays out and is named in
/// <see cref="Unread"/>.
/// </summary>
public static partial class EdbModel
{
    /// <summary>The change at the top and at the bottom in a temperature load of SAFE's file: its last two numbers, or the one in T
    /// when both are 0, as SAFE 20.1 saved a frame's temperature set by its API (frame-temp.FDB, 2026-12-14).</summary>
    internal static (double Top, double Bottom) SafeTopAndBottom(Value load) =>
        (load.Items![^3].Double, load.Items[^2].Double) is var (top, bottom) && top == 0 && bottom == 0 && load.Field("T")!.Double is var t ? (t, t) : (top, bottom);

    /// <summary>Where each item of the text file comes from: the heading, the line's first word, the item's word, the
    /// record class and its field (a name from the layouts, or a place), and how the value is turned. A writer of the
    /// .edb reads this the other way round.</summary>
    public sealed record Source(string Heading, string Line, string Item, string Class, string Field, string How);

    public static readonly IReadOnlyList<Source> Sources =
    [
        new("POINT COORDINATES", "POINT", "name", "PointName", "Name", "text; a point whose byte 11 is 1 is the program's own and not written"),
        new("POINT COORDINATES", "POINT", "x y", "PointName", "X, Y", "numbers"),
        new("POINT COORDINATES", "POINT", "dz", "PointName", "DZ", "written when not 0"),
        new("LINE CONNECTIVITIES", "LINE", "name", "LineBay", "Name", "section 3 lists 2 to 4: COLUMN, BEAM, BRACE"),
        new("LINE CONNECTIVITIES", "LINE", "points", "LineBay", "PointI, PointJ", "1-based places in the PointName list"),
        new("LINE CONNECTIVITIES", "LINE", "story delta", "LineBay", "JStoryDelta", "whole number"),
        new("AREA CONNECTIVITIES", "AREA", "name", "AreaBay", "Name", "the last three lists of section 3: PANEL, FLOOR, AREA"),
        new("AREA CONNECTIVITIES", "AREA", "points", "AreaBay", "field 5", "1-based places in the PointName list"),
        new("AREA CONNECTIVITIES", "AREA", "story deltas", "AreaBay", "field 6", "one whole number a point"),
        new("POINT ASSIGNS", "POINTASSIGN", "point story", "Joint", "Number, Story", "point place; story 1-based from the top"),
        new("POINT ASSIGNS", "POINTASSIGN", "RESTRAINT", "JointRestraint", "field 2", "six flags UX UY UZ RX RY RZ"),
        new("POINT ASSIGNS", "POINTASSIGN", "INCLUDEINANALYSISMESH", "Joint", "field 48", "1 Yes; a joint with 0 and no restraint is not written"),
        new("POINT ASSIGNS", "POINTASSIGN", "USERJOINT", "Joint", "field 15", "1 Yes"),
        new("POINT OBJECT LOADS", "POINTLOAD", "FORCE", "JointForceLoad", "field 2, field 4, field 5", "pattern place; FX FY FZ MX MY MZ (those not 0); field 5 1 is the program's own (automatic wind) and not written"),
        new("POINT OBJECT LOADS", "POINTLOAD", "GROUNDDISP", "JointGroundDisplacementLoad", "field 2, field 4", "pattern place; UX UY UZ RX RY RZ (those not 0), in the joint's second list (L09)"),
        new("POINT OBJECT LOADS", "POINTLOAD", "TEMP", "JointTemperatureLoad", "LoadPattern, T", "LC pattern, T, in the joint's third list (AS1a)"),
        new("LINE ASSIGNS", "LINEASSIGN", "line story", "Frame", "LineBay, Story, Kind2", "bay place in the list Kind2 names (1 column, 2 beam, 3 brace, 4 null line)"),
        new("LINE ASSIGNS", "LINEASSIGN", "SECTION", "Frame", "Section", "1-based place in the frame sections; an auto select list is in the 8 bytes after it (the first number), and Section is then the size analysed"),
        new("LINE ASSIGNS", "LINEASSIGN", "PROPMOD*", "FrameModifier", "field 10", "A As2 As3 J I22 I33 M W, those not 1"),
        new("LINE ASSIGNS", "LINEASSIGN", "LENGTHOFFI LENGTHOFFJ", "Frame", "AutoOffset, the 8 bytes after it, OffsetJ; format 17: the 24 bytes after it", "written when AutoOffset is 0; the bytes and OffsetJ are ratios of Length; format 17 also RIGIDZONE, the third double, when not 0"),
        new("LINE ASSIGNS", "LINEASSIGN", "ANG", "Frame", "Angle", "degrees, written when not 0"),
        new("LINE ASSIGNS", "LINEASSIGN", "CARDINALPT", "Frame", "CardinalPoint", "written when not 10"),
        new("LINE ASSIGNS", "LINEASSIGN", "MAXSTASPC / MINNUMSTA", "Frame", "StationBySpacing, MaxStaSpacing, MinNumSta", "1 spacing, 0 number"),
        new("LINE ASSIGNS", "LINEASSIGN", "AUTOMESH MESHATINTERSECTIONS", "S_FrameAutoMesh", "field 0", "1 YES (both: no file has them apart)"),
        new("LINE ASSIGNS", "LINEASSIGN", "FLOORMESH", "Frame", "field 123, field 124; formats to 16: 115, 116", "the first 1 when the option is given (OW00 to OW47's .e2k), the second 1 Yes, 0 No"),
        new("LINE ASSIGNS", "LINEASSIGN", "COLSPLICEOVERWRITE", "Frame", "ColumnSplice, ColumnSpliceHeight", "1 from the preferences (not written), 2 None, 3 At Height with the height"),
        new("LINE ASSIGNS", "LINEASSIGN", "NPCLEARLENGTH NPSTARTRD", "Frame", "the 16 bytes after the first four of field 22", "the relative distance, then the clear length; 0 by default (forms-054, N3)"),
        new("LINE ASSIGNS", "LINEASSIGN", "OFFSETSYS", "FrameOffset", "the record", "LOCAL when there, on a line of its own"),
        new("AREA ASSIGNS", "AREAASSIGN", "area story", "Shell", "AreaBay, Story, BayList", "BayList 1 panel, 2 floor, 4 null area"),
        new("AREA ASSIGNS", "AREAASSIGN", "OPENING", "Shell", "Opening", "1 Yes, and nothing else is written"),
        new("AREA ASSIGNS", "AREAASSIGN", "SECTION", "Shell", "Section", "1-based place in the shell properties"),
        new("AREA ASSIGNS", "AREAASSIGN", "PIER", "Shell", "Pier", "1-based place in the piers"),
        new("AREA ASSIGNS", "AREAASSIGN", "DIAPH", "Shell", "Diaphragm", "1-based place in the diaphragms"),
        new("AREA ASSIGNS", "AREAASSIGN", "ANG", "Shell", "Angle", "degrees, written when not 0"),
        new("AREA ASSIGNS", "AREAASSIGN", "OBJMESHTYPE", "Shell", "WallMesh, field 40", "wall: -2 AUTOMESH, -1 AUTOMESH MESHVERT field 50 MESHHORIZ field 49, else DEFAULT; floor field 40: 0 DEFAULT, -2 NOAUTOMESH, -3 MESHN1XN2 fields 46 47, -4 AUTOMESH MESHAT fields 41 42, MAXMESHSIZE field 45 when field 44 is 1, 5 none"),
        new("AREA ASSIGNS", "AREAASSIGN", "ADDRESTRAINT", "Shell", "field 52", "a floor 1 Yes, 0 No (format 26 has no such byte: Yes); a wall by field 51 (AS1a's W3, No)"),
        new("AREA ASSIGNS", "AREAASSIGN", "CARDINALPOINT", "Shell", "InsertionTop", "1 TOP, 0 MIDDLE, -1 BOTTOM"),
        new("AREA ASSIGNS", "AREAASSIGN", "TRANSFORMSTIFFNESSFOROFFSETS", "Shell", "the third after InsertionTop", "1 Yes, 0 No"),
        new("FRAME OBJECT LOADS", "LINELOAD", "TEMP", "TemperatureLoad", "LoadPattern, T", "LC pattern, T"),
        new("FRAME OBJECT LOADS", "LINELOAD", "UNIFF UNIFM TRAPF TRAPM", "FrameDistributedLoad", "ForceOrMoment, Dir, field 7, RDStart, RDEnd, FStart, FEnd", "1 force 2 moment; Dir 1 2 3 local, 6 GRAV; field 7 1 uniform"),
        new("SHELL OBJECT LOADS", "AREALOAD", "UNIFLOADSET", "Shell", "LoadSet (four bytes); format 26: the last byte of the Hinge record", "1-based place in the shell uniform load sets"),
        new("SHELL OBJECT LOADS", "AREALOAD", "TEMP", "ShellTemperatureLoad", "LoadPattern, T", "LC pattern, T"),
        new("SHELL OBJECT LOADS", "AREALOAD", "UNIFF", "ShellUniformLoad", "LoadPattern, Dir, Load", "Dir 6 GRAV"),
        new("SHELL OBJECT LOADS", "AREALOAD", "NONUNIF", "ShellNonUniformLoad", "LoadPattern, A, B, C, D, Dir, Restriction", "Restriction 0 All, 1 Zero Negative"),
        new("SHELL OBJECT LOADS", "AREALOAD", "WINDPRESS", "ShellWindPressureLoad", "Windward, LoadPattern, Cp", "Windward 1 YES, 2 NO"),
        new("DEVELOPED ELEVATIONS", "ELEVATION", "name PTCOORDS", "DevelopedElevation", "Name, fields 6 and 7", "x and y lists, written as singles"),
        new("PROJECT INFORMATION", "PROJECTINFO", "CLIENTNAME PROJECTNAME COMPANYNAME ENGINEER MODELNAME MODELDESCRIPTION", "ProjectInformation", "1, 2, Title1, 6, Title2, 10", "the same fields as TITLE1 and TITLE2"),
        new("LOG", "STARTCOMMENTS", "the lines", "section 11", "its first text", "one line each"),
        new("GROUPS", "GROUP", "POINT LINE AREA", "Group", "the three lists after NPoints, NLines, NAreas", "1-based places in the joints, frames and shells"),
    ];

    /// <summary>Items of the program's text file this version does not read from the .edb yet, with why.</summary>
    public static readonly IReadOnlyList<string> Unread =
    [
        "LINEASSIGN RIGIDZONE in Frame format 16 and older: only format 17 has shown a user rigid zone factor (tables-a)",
        "LINEASSIGN COLSPLICEHEIGHT: only 0 seen, so the height field (the double after ColumnSplice) is not proven by a value",
        "SHELLPROP ONEWAYLOADDIST \"No\": only the \"Yes\" of a membrane slab is seen (field 5 of the shell property)",
        "DIMLINE DEFAULTSYSTEM when a model has more than one grid system: written as the first, as every file seen has it; the field that picks another is not proven",
        "DIMLINE of a DimensionLine record of another shape than the small sample's four (fields 0 to 7: 0, GUID, 1, 0, ten 1, ten 1, 1, 1)",
    ];

    /// <summary>Each joint, frame and shell record of an open file by its label and story (<see cref="EdbObjectIds"/>).</summary>
    internal static List<(EdbObjectIds.Key Key, Value Record)> ObjectRecords(ProgramModel model)
    {
        Value S(int n) => model.Section(n);
        return [.. new Writer(model.File.Program, model.File.Version2, S(1), S(2), S(5), S(6), S(7), S(8), S(3), S(4)).ObjectRecords()];
    }

    sealed partial class Writer
    {
        readonly Value? s3, s4;
        /// <summary>Sections 9 (views, developed elevations) and 11 (the log), when read.</summary>
        public Value? S9 { get; init; }
        public Value? S10 { get; init; }
        public Value? S11 { get; init; }
        List<Value> pointNames = [], joints = [], frames = [], shells4 = [];
        List<List<Value>> lineBays = [], areaBays = [];
        List<string> piers = [], spandrels = [], loadSets = [];

        // List 4 holds the null lines (Draw > Draw Null Lines): LINE "L1" LINE "830" "1027" 0 in ETABS 23.2's .$et of
        // R26 on Ahmed's run copy (2026-12-05), Kind2 4 on the frame record.
        static readonly string[] LineKinds = ["COLUMN", "BEAM", "BRACE", "LINE"];
        static readonly string[] AreaKinds = ["PANEL", "FLOOR", "AREA"];

        void Objects()
        {
            piers = s8.Items!.Where(v => v.Kind == Kind.List && v.Items is not null).SelectMany(v => v.Items!).Where(v => v.Class == "WallPier").Select(p => p.Field("Name")!.Text).ToList();
            spandrels = s8.Items!.Where(v => v.Kind == Kind.List && v.Items is not null).SelectMany(v => v.Items!).Where(v => v.Class == "WallSpandrel").Select(p => p.Field("Name")!.Text).ToList();
            loadSets = Records(s6, 1).Select(r => r.Field("Name")!.Text).ToList();
            if (s3?.Items is null || s4?.Items is null) return;
            pointNames = Records(s3, 0);
            lineBays = [Records(s3, 1), Records(s3, 2), Records(s3, 3), Records(s3, 4)];
            var n = s3.Items.Count;
            areaBays = [Records(s3, n - 3), Records(s3, n - 2), Records(s3, n - 1)];
            joints = Records(s4, 0);
            frames = Records(s4, 1);
            shells4 = Records(s4, 2);
        }

        /// <summary>After <see cref="Write"/>: each object's unique name (its record's Name) by the .e2k's names.</summary>
        public ObjectNames Names()
        {
            var j = new Dictionary<(string, string), string>();
            // Not the joints on ETABS's own points (OwnPoint): the model has not got them, and a new floor whose corners the Engine named 19 and 20
            // was put on two diaphragms' centres of those names; the read back refused the save (RS1P.EDB, 2026-12-31).
            // A joint the user drew alone stands on such a point too and is the model's (AS1a's 214 and 216, with loads on them).
            foreach (var x in joints.Where(x => SafeFile || !OwnPoint(x.Field("Number")!.Number) || x.Items![28] is not { Kind: Kind.Double } on || BitConverter.ToInt32(on.Bytes, 0) == 0)) j.TryAdd(Where(x), x.Field("Name")!.Text);
            var centres = new Dictionary<(string, string), string>();
            if (!SafeFile) foreach (var x in joints.Where(x => OwnPoint(x.Field("Number")!.Number))) centres.TryAdd(Where(x), x.Field("Name")!.Text);
            var f = new Dictionary<(string, string), string>();
            var seconds = new Dictionary<(string, string), List<string>>();
            foreach (var x in frames)
            {
                var key = (LineName(x), Story(x.Field("Story")!.Number));
                if (f.TryAdd(key, x.Field("Name")!.Text)) continue;
                if (!seconds.TryGetValue(key, out var more)) seconds[key] = more = [];
                more.Add(x.Field("Name")!.Text);
            }
            var a = new Dictionary<(string, string), string>();
            foreach (var x in shells4) a.TryAdd((AreaName(x), Story(x.Field("Story")!.Number)), x.Field("Name")!.Text);
            // The combinations ETABS's .e2k leaves out: its default design ones (request 13, K06).
            var auto = Records(s6, 5).Where(c => c.Items is { Count: > 53 } ci && ci[ComboAuto(c)].Number == 1).Select(c => c.Field("Name")!.Text).ToHashSet(StringComparer.Ordinal);
            return new ObjectNames(j, f, a) { AutoCombos = auto, Centres = centres, Seconds = seconds, ColumnBars = EdbSave.ColumnBarNames(s2) };
        }

        /// <summary>Each joint, frame and shell record by the .e2k's own names, with no text written first.</summary>
        public IEnumerable<(EdbObjectIds.Key Key, Value Record)> ObjectRecords()
        {
            Objects();
            stories = StoryRecords().Select(s => s.Field("Name")!.Text).ToList();
            return joints.Select(x => (new EdbObjectIds.Key(EdbObjectIds.Kind.Joint, Where(x).Point, Where(x).Story), x))
                .Concat(frames.Select(x => (new EdbObjectIds.Key(EdbObjectIds.Kind.Frame, LineName(x), Story(x.Field("Story")!.Number)), x)))
                .Concat(shells4.Select(x => (new EdbObjectIds.Key(EdbObjectIds.Kind.Shell, AreaName(x), Story(x.Field("Story")!.Number)), x)));
        }

        /// <summary>Puts on their story the user's joints nothing is connected to. The program's text has no line for one, so a
        /// joint drawn by itself (add_joints) was in the saved file but gone from the Engine when the file was opened again:
        /// Align, Merge and Delete no longer found it (SAFE rerun on RC-PN, 2026-12-23). A joint on one of the program's own
        /// points, or on a point an object of the model uses, is left out as before. Call after <see cref="Write"/>.</summary>
        public void PutLoneJoints(StructuralModel model)
        {
            var used = model.Lines.SelectMany(l => new[] { l.PointI, l.PointJ }).Concat(model.Areas.SelectMany(a => a.PointNames)).Concat((model.Links ?? []).SelectMany(l => new[] { l.PointI, l.PointJ })).Concat(StorySpans.Openings(model).SelectMany(o => o.Points)).ToHashSet(StringComparer.Ordinal);
            var points = model.Points.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var have = model.PointAssigns.Select(a => (a.Point, a.Story)).ToHashSet();
            foreach (var j in joints)
            {
                if (I(j, 15) == 0 || j.Field("NumConnected")!.Number != 0 || OwnPoint(j.Field("Number")!.Number)) continue;
                var (point, story) = Where(j);
                if (points.Contains(point) && !used.Contains(point) && have.Add((point, story))) model.PointAssigns.Add(new PointAssign { Point = point, Story = story });
            }
        }

        /// <summary>Puts each frame's slab line release (fields 129 and 130, shear and moment, each [left, right]: R27-R29 on
        /// Ahmed's run copy, 2026-12-05: shear left only gave 129 [1,0]) on its assignment, as the program's table
        /// row: the .e2k has no keyword for it. Call after <see cref="Write"/>.</summary>
        public void PutSlabLineReleases(StructuralModel model)
        {
            foreach (var f in frames)
            {
                // Frames before ETABS 23 (Frame@14 to 16, SAFE 20.1's too) have the two 8 places earlier (EdbEdits.FAt).
                var at = f.Format <= 16 ? 121 : 129;
                if (f.Items is not { Count: > 130 } items || items[at].Items is not { Count: 2 } shear || items[at + 1].Items is not { Count: 2 } moment) continue;
                if (shear.All(v => v.Number == 0) && moment.All(v => v.Number == 0)) continue;
                var (label, story) = (LineName(f), Story(f.Field("Story")!.Number));
                if (model.LineOn(label, story) is not { } assign) continue;
                var row = SlabDefs.LineReleaseRow(new SlabDefs.LineRelease(label, story, shear[0].Number != 0, moment[0].Number != 0, shear[1].Number != 0, moment[1].Number != 0), "");
                row.Remove("UniqueName");
                AssignTables.Set(assign, new Dictionary<string, List<Dictionary<string, string>>> { [SlabDefs.LineReleaseTable] = [row] });
            }
        }

        bool OwnPoint(long oneBased) => oneBased >= 1 && oneBased <= pointNames.Count && I(pointNames[(int)oneBased - 1], 11) != 0;
        string PointName(long oneBased) => oneBased >= 1 && oneBased <= pointNames.Count ? pointNames[(int)oneBased - 1].Field("Name")!.Text : "#" + oneBased;
        string Story(long oneBased) => Name(stories, oneBased);

        void PointCoordinates()
        {
            Heading("POINT COORDINATES");
            foreach (var p in pointNames)
            {
                if (I(p, 11) != 0) continue;
                var dz = p.Field("DZ")!.Double;
                Line(["POINT", Q(p.Field("Name")!.Text), N(p.Field("X")!.Double), N(p.Field("Y")!.Double), .. dz != 0 ? [N(dz)] : Array.Empty<string>()]);
            }
        }

        void LineConnectivities()
        {
            Heading("LINE CONNECTIVITIES");
            for (var k = 0; k < lineBays.Count; k++)
                foreach (var b in lineBays[k])
                    Line("LINE", Q(b.Field("Name")!.Text), LineKinds[k], Q(PointName(b.Field("PointI")!.Number)), Q(PointName(b.Field("PointJ")!.Number)), Whole(b.Field("JStoryDelta")!.Number));
        }

        void AreaConnectivities()
        {
            Heading("AREA CONNECTIVITIES");
            for (var k = 0; k < areaBays.Count; k++)
                foreach (var b in areaBays[k])
                {
                    var points = List(b, 5);
                    var deltas = List(b, 6);
                    Line(["AREA", Q(b.Field("Name")!.Text), AreaKinds[k], Whole(points.Count), .. points.Select(p => Q(PointName(p.Number))), .. deltas.Select(d => Whole(d.Number))]);
                }
        }

        /// <summary>A joint's point and story names.</summary>
        /// <summary>The point and story of the joint of a unique name, or null.</summary>
        (string Point, string Story)? JointAt(string unique) => joints.FirstOrDefault(j => j.Field("Name")?.Text == unique) is { } j ? Where(j) : null;

        (string Point, string Story) Where(Value joint) => (PointName(joint.Field("Number")!.Number), Story(joint.Field("Story")!.Number));

        string LineName(Value frame)
        {
            var list = (int)frame.Field("Kind2")!.Number - 1;
            var bay = frame.Field("LineBay")!.Number;
            return list >= 0 && list < lineBays.Count && bay >= 1 && bay <= lineBays[list].Count ? lineBays[list][(int)bay - 1].Field("Name")!.Text : "#" + bay;
        }

        static readonly Dictionary<long, int> AreaListOf = new() { [1] = 0, [2] = 1, [4] = 2 };

        string AreaName(Value shell)
        {
            var list = AreaListOf.GetValueOrDefault(shell.Field("BayList")!.Number, -1);
            var bay = shell.Field("AreaBay")!.Number;
            return list >= 0 && bay >= 1 && bay <= areaBays[list].Count ? areaBays[list][(int)bay - 1].Field("Name")!.Text : "#" + bay;
        }

        /// <summary>The groups (not the program's own "All"), their design flags and the objects they hold.</summary>
        // Section cuts of the shapes ETABS's saves showed (I08, Q01, E1, E2); see EdbSectionCuts.
        void SectionCuts()
        {
            if (s7.Field("SectionCuts")?.Items is not { Count: > 0 } cuts) return;
            // The group by its place in the group list from 1 (Q01 of batch Q).
            var groups = Records(s7, 0).Select(g => g.Field("Name")!.Text).ToList();
            var proven = cuts.Select(c => EdbSectionCuts.Read(c, groups)).OfType<EdbSectionCuts.Cut>().ToList();
            if (proven.Count == 0) return;
            Heading(EdbSectionCuts.Heading);
            foreach (var c in proven)
                foreach (var l in EdbSectionCuts.Lines(c)) text.Append("  ").Append(l).Append("\r\n");
        }

        void Groups()
        {
            Heading("GROUPS");
            foreach (var g in AllRecords(s7).Where(r => r.Class == "Group" && I(r, 1) == 0))
            {
                var name = Q(g.Field("Name")!.Text);
                Line("GROUP", name);
                if (g.Field("SteelDesign")!.Number != 0) Line("GROUP", name, "STEELDESIGN");
                if (g.Field("ConcreteDesign")!.Number != 0) Line("GROUP", name, "CONCRETEDESIGN");
                if (g.Field("CompositeDesign") is { Number: not 0 }) Line("GROUP", name, "COMPOSITEDESIGN");
                if (joints.Count == 0) continue;
                var at = g.Items!.IndexOf(g.Field("NPoints")!);
                foreach (var j in List(g, at + 1))
                    if (j.Number >= 1 && j.Number <= joints.Count) { var (p, s) = Where(joints[(int)j.Number - 1]); Line("GROUP", name, "POINT", Q(p), Q(s)); }
                at = g.Items.IndexOf(g.Field("NLines")!);
                foreach (var f in List(g, at + 1))
                    if (f.Number >= 1 && f.Number <= frames.Count) { var fr = frames[(int)f.Number - 1]; Line("GROUP", name, "LINE", Q(LineName(fr)), Q(Story(fr.Field("Story")!.Number))); }
                at = g.Items.IndexOf(g.Field("NAreas")!);
                foreach (var a in List(g, at + 1))
                    if (a.Number >= 1 && a.Number <= shells4.Count) { var sh = shells4[(int)a.Number - 1]; Line("GROUP", name, "AREA", Q(AreaName(sh)), Q(Story(sh.Field("Story")!.Number))); }
            }
        }

        static readonly string[] Restraints = ["UX", "UY", "UZ", "RX", "RY", "RZ"];

        void PointAssigns()
        {
            Heading("POINT ASSIGNS");
            foreach (var j in joints)
            {
                var restraint = j.Items![35];
                var flags = restraint.Class is null ? [] : List(restraint, 2);
                var fixedDofs = Restraints.Where((_, i) => i < flags.Count && flags[i].Number != 0).ToList();
                var inMesh = I(j, 48) != 0;
                // A panel zone (field 39, the 1-based place in the panel zone properties) on a line of its own, as ETABS
                // 23.2 writes it (POINTASSIGN "756" "ROOF-TOC" PANELZONE "PZone2", big test on Ahmed's run copy 2026-12-05).
                if (I(j, 39) is var zone && zone > 0) { var (zp, zs) = Where(j); Line("POINTASSIGN", Q(zp), Q(zs), "PANELZONE", Q(Name(Records(s2, 13).Select(z => z.Field("Name")!.Text).ToList(), zone))); }
                // A joint's point spring: the 1-based place of its property in field 13, an eight-byte slot, in ETABS 23.2
                // (edits2/28: PointObj.SetSpring) as in SAFE 20.1 (its own save of CPM-PS1 assigned to joint 12,
                // safe20-edits4/04, Ehab 2026-12-06).
                // The place is the slot's low four bytes: the run copy's ROOF-TOC joints 41, 396 and 399 hold 5 in its high
                // four and no spring (ETABS 23.2's own export of W02 has no SPRINGPROP line, 2026-12-06).
                var spring = j.Items[13].Kind == Kind.Double ? BitConverter.ToInt32(j.Items[13].Bytes, 0) : 0;
                // A joint's own diaphragm: the 1-based place in the diaphragms, the low four bytes of the eight-byte slot 28
                // (edits3 140: joint 1 at Story2 to D2, which ETABS 23.2 exports as POINTASSIGN "1" "Story2" DIAPH "D2";
                // 0.4.113 run bug 16, Ehab 2026-12-07).
                var jointDiaphragm = j.Items[28].Kind == Kind.Double ? BitConverter.ToInt32(j.Items[28].Bytes, 0) : 0;
                // A joint of the user's that stands on its own is on such a point too, and is in ETABS's text all the same (AS1a's 69, 151 to 219: no
                // object on them and no diaphragm's own): an exported .e2k has it, the Engine's model does not (2026-12-31).
                if (!SafeFile && OwnPoint(j.Field("Number")!.Number) && I(j, 15) != 0 && jointDiaphragm == 0 && j.Field("NumConnected")!.Number == 0)
                {
                    var (own, level) = Where(j);
                    var at = pointNames[(int)j.Field("Number")!.Number - 1];
                    var dz = at.Field("DZ")!.Double;
                    LoneJoints.Add((own, $"  POINT  {Q(own)}  {N(at.Field("X")!.Double)}  {N(at.Field("Y")!.Double)}{(dz != 0 ? "  " + N(dz) : "")}",
                        $"  POINTASSIGN  {Q(own)}  {Q(level)}{(fixedDofs.Count > 0 ? $"  RESTRAINT  {Q(string.Join(" ", fixedDofs))}" : "")}{(spring > 0 ? $"  SPRINGPROP  {Q(Name(SpringNames("PointSprings"), spring))}" : "")}{(inMesh ? "  INCLUDEINANALYSISMESH  \"Yes\"" : "")}  USERJOINT  \"Yes\""));
                    continue;
                }
                if (!inMesh && fixedDofs.Count == 0 && spring <= 0 && jointDiaphragm == 0 && !(I(j, 15) != 0 && OnTendon(j)))
                {
                    // A joint that has only the user's own mark: for the text file alone (E1 of 2026-12-31).
                    if (!SafeFile && I(j, 15) != 0 && !OwnPoint(j.Field("Number")!.Number) && Where(j) is var (marked, at15)) UserJoints.Add($"  POINTASSIGN  {Q(marked)}  {Q(at15)}  USERJOINT {Q("Yes")}");
                    continue;
                }
                // A joint on one of the program's own points (byte 11, which POINT COORDINATES leaves out) has no line either:
                // the run copy's diaphragm joints 41, 396, 399... (DIAPH "D-RF-01" USERJOINT) are not in ETABS 23.2's own
                // text of the same file (R00-resave-unchanged: 4501 POINTASSIGN lines, the Engine had 16 more). Read in,
                // they named points the model has not got, and every save after a step that touched them was refused
                // (0.4.115 every-command test: set_lateral_load, check_model, save_model_as, import_tables_excel).
                if (OwnPoint(j.Field("Number")!.Number)) continue;
                var (p, s) = Where(j);
                var words = new List<string> { "POINTASSIGN", Q(p), Q(s) };
                if (fixedDofs.Count > 0) words.AddRange(["RESTRAINT", Q(string.Join(" ", fixedDofs))]);
                if (jointDiaphragm != 0) words.AddRange(["DIAPH", Q(jointDiaphragm < 0 ? EdbEdits.Disconnected : Name(diaphragms, jointDiaphragm))]);
                if (spring > 0) words.AddRange(["SPRINGPROP", Q(Name(SpringNames("PointSprings"), spring))]);
                if (inMesh) words.AddRange(["INCLUDEINANALYSISMESH", Q("Yes")]);
                if (I(j, 15) != 0) words.AddRange(["USERJOINT", Q("Yes")]);
                Line([.. words]);
            }
        }

        static readonly string[] Forces = ["FX", "FY", "FZ", "MX", "MY", "MZ"];

        void PointLoads()
        {
            Heading("POINT OBJECT LOADS");
            foreach (var j in joints)
                foreach (var load in Records(j, 36).Where(l => l.Class == "JointForceLoad" && I(l, 5) == 0))
                {
                    var (p, s) = Where(j);
                    var values = List(load, 4);
                    var words = new List<string> { "POINTLOAD", Q(p), Q(s), "TYPE", Q("FORCE"), "LC", Q(Name(patterns, I(load, 2))) };
                    for (var i = 0; i < Forces.Length && i < values.Count; i++)
                        if (values[i].Double != 0) words.AddRange([Forces[i], N(values[i].Double)]);
                    Line([.. words]);
                }
            // Ground displacements (Assign > Joint Loads > Displacement), the joint's second list (L09, 2026-12-05).
            foreach (var j in joints)
                foreach (var load in Records(j, 37).Where(l => l.Class == "JointGroundDisplacementLoad"))
                {
                    var (p, s) = Where(j);
                    var values = List(load, 4);
                    var words = new List<string> { "POINTLOAD", Q(p), Q(s), "TYPE", Q("GROUNDDISP"), "LC", Q(Name(patterns, I(load, 2))) };
                    for (var i = 0; i < Displacements.Length && i < values.Count; i++)
                        if (values[i].Double != 0) words.AddRange([Displacements[i], N(values[i].Double)]);
                    Line([.. words]);
                }
            PointTemperatures();
        }

        // Temperatures (Assign > Joint Loads > Temperature), the joint's third list (AS1a, 2026-12-23).
        void PointTemperatures()
        {
            foreach (var j in joints)
                foreach (var load in Records(j, EdbEdits.JTemperatures).Where(l => l.Class == "JointTemperatureLoad"))
                {
                    var (p, s) = Where(j);
                    Line("POINTLOAD", Q(p), Q(s), "TYPE", Q("TEMP"), "LC", Q(Name(patterns, load.Field("LoadPattern")!.Number)), "T", N(load.Field("T")!.Double));
                }
        }

        static readonly string[] Displacements = ["UX", "UY", "UZ", "RX", "RY", "RZ"];

        static readonly string[] FrameModifierWords = ["PROPMODA", "PROPMODA2", "PROPMODA3", "PROPMODT", "PROPMODI22", "PROPMODI33", "PROPMODM", "PROPMODW"];

        // A frame's automatic ASCE 41-17 hinges, as ETABS 23.2 writes them (edits4 410 beam, 410b column; N04 two on beam
        // B608, 2026-12-05): a distribution line, then each hinge, a beam's followed by its hysteresis. A frame whose
        // hinges are not all the auto hinge the writer makes is left out, as before.
        void FrameHinges()
        {
            var lines = new List<string[]>();
            foreach (var f in frames)
            {
                if (f.Items is not { Count: > EdbEdits.FHinge } || EdbEdits.AutoHinges(f.Items[EdbEdits.FHinge]) is not { } hinges) continue;
                string[] Head(params string[] rest) => ["HINGEASSIGN", Q(LineName(f)), Q(Story(f.Field("Story")!.Number)), .. rest];
                lines.Add(Head("HINGEDISTRTYPE", Q("User Defined")));
                foreach (var (column, distance) in hinges)
                    if (column)
                        lines.Add(Head("AUTOHINGETYPE", Q("ASCE41-17"), "TABLEITEM", Q("Concrete Columns"), "DOF", Q("PM2M3"), "COLUMNBEHAVIOR", Q("Not Controlled"),
                            "STRLIMRATIO", "1.1", "LOCATIONTYPE", Q("RelDist"), "RDISTANCE", N(distance), "LENGTHOWTYPE", Q("None"), "SAVEINDIVFIBER", Q("No")));
                    else
                    {
                        lines.Add(Head("AUTOHINGETYPE", Q("ASCE41-17"), "TABLEITEM", Q("Concrete Beams"), "DOF", Q("M3"),
                            "STRLIMRATIO", "1.1", "LOCATIONTYPE", Q("RelDist"), "RDISTANCE", N(distance), "LENGTHOWTYPE", Q("None"), "SAVEINDIVFIBER", Q("No")));
                        lines.Add(Head("HYSTYPE", Q("Isotropic")));
                    }
            }
            if (lines.Count == 0) return;
            Heading("FRAME HINGE ASSIGNMENTS");
            foreach (var l in lines) Line(l);
        }

        // A frame's curve, as ETABS 23.2 writes it under $ LINE CURVE DATA: type 1 a circular arc through I, J and a third
        // point (F1's B13), 2 multilinear and 4 spline (tension 0) through I, the inner points, J (G06a, G06b; 2026-12-14).
        // A spline whose other fields are not 0 (its tension unlearnt) and other types are not written out.
        void LineCurves()
        {
            static string? Type(Value c) => c.Items![0].Number switch { 1 => "Circular Curve", 2 => "Multilinear Curve", 3 when c.Items[1].Number == 0 && c.Items[2].Number == 0 => "Bezier Curve", 4 => "Spline Curve", _ => null };
            var curved = frames.Where(f => f.Field("Curve") is { Items: { Count: > 6 } c } cv && Type(cv) is not null && c[3].Number >= 3 && c[4].Items?.Count == c[3].Number).ToList();
            if (curved.Count == 0) return;
            Heading("LINE CURVE DATA");
            foreach (var f in curved)
            {
                var cv = f.Field("Curve")!;
                var c = cv.Items!;
                var n = (int)c[3].Number;
                string[] head = ["LINECURVEDATA", Q(LineName(f)), Q(Story(f.Field("Story")!.Number))];
                var type = Type(cv)!;
                Line([.. head, "CURVETYPE", Q(type), "NUMCURVEPTS", n.ToString(System.Globalization.CultureInfo.InvariantCulture), .. type == "Spline Curve" ? new[] { "TENSION", N(EdbEdits.CurveTension(cv)) } : []]);
                for (var p = 0; p < n; p++)
                    Line([.. head, "POINT", (p + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "GLOBALX", N(c[4].Items![p].Double), "GLOBALY", N(c[5].Items![p].Double), "GLOBALZ", N(c[6].Items![p].Double)]);
            }
        }

        internal readonly List<(string Point, string Place, string Assign)> LoneJoints = [];
        internal readonly List<string> UserJoints = [];

        void LineAssigns()
        {
            Heading("LINE ASSIGNS");
            foreach (var f in frames)
            {
                var words = new List<string> { "LINEASSIGN", Q(LineName(f)), Q(Story(f.Field("Story")!.Number)) };
                var section = f.Field("Section")!.Number;
                // A beam whose section was taken away by Convert Beams to Slab Areas (B1's .e2k, 2026-12-31): SECTION "NONE", and its place,
                // releases, offsets and the rest as it had them, or a beam at the top centre could not be saved so.
                var bare = section == 0 && f.Field("Kind2")!.Number != 4 && f.Items![EdbEdits.FDesignProcedure].Number == EdbEdits.NoDesign;
                if (section == 0 && f.Field("Kind2")!.Number == 4)
                {
                    // A null line: SECTION "NONE" with its stations and mesh, as R26's .$et writes it.
                    words.AddRange(["SECTION", Q("NONE")]);
                    if (f.Field("StationBySpacing")!.Number != 0) words.AddRange(["MAXSTASPC", N(f.Field("MaxStaSpacing")!.Double)]);
                    else words.AddRange(["MINNUMSTA", Whole(f.Field("MinNumSta")!.Number)]);
                    if (Child(f, "S_FrameAutoMesh") is { } nullMesh && I(nullMesh, 0) != 0) words.AddRange(["AUTOMESH", Q("YES"), "MESHATINTERSECTIONS", Q("YES")]);
                    if (EdbEdits.InFloorMesh(f) is { } nullIn) words.AddRange([AssignTables.FloorMeshWord, Q(nullIn ? "Yes" : "No")]);
                }
                if (section > 0 || bare)
                {
                    // A frame given an auto select list keeps the list beside the size it is analysed with: the .e2k names the list.
                    words.AddRange(["SECTION", Q(bare ? "NONE" : Name(frameSections, EdbEdits.AutoListOf(f) is var list and > 0 ? list : section))]);
                    // Overwrite Frame Design Procedure: turned in sign when the user gave it (PREFS2: -1 beside DESIGN "STEEL", -3 beside "COMPOSITE").
                    if (!SafeFile && f.Items![EdbEdits.FDesignProcedure].Number is < 0 and var given && Array.Find(DesignChoices.Procedures, p => p.Number == -given) is { Word: { } procedure }) words.AddRange([DesignChoices.ProcedureWord, Q(procedure)]);
                    if (Child(f, "FrameModifier") is { } modifier)
                    {
                        var mods = List(modifier, 10);
                        for (var i = 0; i < mods.Count && i < FrameModifierWords.Length; i++)
                            if (mods[i].Double != 1) words.AddRange([FrameModifierWords[i], N(mods[i].Double)]);
                    }
                    var auto = f.Field("AutoOffset")!;
                    var at = f.Items!.IndexOf(auto);
                    if (auto.Number == 0 && f.Format <= 16)
                    {
                        var length = f.Field("Length")!.Double;
                        var ratioI = BitConverter.ToDouble(Bytes([.. f.Items.GetRange(at + 1, 8)]));
                        words.AddRange(["LENGTHOFFI", N(ratioI * length), "LENGTHOFFJ", N(f.Field("OffsetJ")!.Double * length)]);
                        // SAFE 20.1's Frame@14, and SAFE 20.3's 15, field for field the same: the rigid zone factor in the 8 bytes after OffsetJ (EdbEdits.SetEndOffsets); ETABS 20.0 to 22.0's 14 to 16 too (2027-01-02).
                        if (f.Format is >= 14 && BitConverter.ToDouble(Bytes([.. f.Items.GetRange(at + 10, 8)])) is var rigid && rigid is > 0 and <= 1) words.AddRange(["RIGIDZONE", N(rigid)]);
                    }
                    else if (auto.Number == 0)
                    {
                        // Format 17 (23.x): the 29 bytes after AutoOffset are the I and J offsets as ratios of the length, the
                        // rigid zone factor, then 5 bytes (B3 on Story2 of the tables-a capture: 310, 470 and 0.5 on 6000).
                        var length = f.Field("Length")!.Double;
                        double Ratio(int k) => BitConverter.ToDouble(Bytes([.. f.Items.GetRange(at + 1 + 8 * k, 8)]));
                        words.AddRange(["LENGTHOFFI", N(Ratio(0) * length), "LENGTHOFFJ", N(Ratio(1) * length)]);
                        if (Ratio(2) != 0) words.AddRange(["RIGIDZONE", N(Ratio(2))]);
                    }
                    else if (!SafeFile && f.Format >= 17 && BitConverter.ToDouble(Bytes([.. f.Items.GetRange(at + 17, 8)])) is var zone && zone is > 0 and <= 1)
                        words.AddRange(["RIGIDZONE", N(zone)]); // automatic lengths with a factor (AS1c's B29: RIGIDZONE 0.6 alone)
                    // The same factor in ETABS 20.0 to 22.0's own record, where it stands after OffsetJ (2027-01-02).
                    else if (!SafeFile && f.Format is >= 14 and <= 16 && BitConverter.ToDouble(Bytes([.. f.Items.GetRange(at + 10, 8)])) is var own && own is > 0 and <= 1)
                        words.AddRange(["RIGIDZONE", N(own)]);
                    // The labels list of six eight-byte slots (field 64): the releases in the first three (EdbEdits.SetFrameReleases;
                    // P, V2, V3 and T were left out until 2026-12-23), the pier and spandrel labels in the sixth.
                    // Frame@14 to 16 keep the six slots eight places earlier, at 56 (safe20-edits4/07; ETABS 20.2's own Default file, whose
                    // 72 releases were lost as it was read, 2026-12-23).
                    var slots = f.Items[f.Format <= 16 ? 56 : 64].Items is { Count: 6 } six && six.All(v => v.Kind == Kind.Double) ? six : null;
                    if (slots is not null && EdbEdits.ReleasesOf(slots) is { } release) words.AddRange(["RELEASE", Q(EdbSave.ReleaseText(release))]);
                    var angle = f.Field("Angle")!.Double;
                    if (angle != 0) words.AddRange(["ANG", N(angle)]);
                    var cardinal = f.Field("CardinalPoint")!.Number;
                    if (cardinal != 10) words.AddRange(["CARDINALPT", Whole(cardinal)]);
                    // The flag beside the cardinal point (field 61): 1 transforms the stiffness for the offsets.
                    if (I(f, f.Format <= 16 ? 53 : 61) == 1) words.AddRange(["TRANSFORMSTIFF", Q("Yes")]);
                    if (f.Field("StationBySpacing")!.Number != 0) words.AddRange(["MAXSTASPC", N(f.Field("MaxStaSpacing")!.Double)]);
                    else words.AddRange(["MINNUMSTA", Whole(f.Field("MinNumSta")!.Number)]);
                    // The sixth slot: the pier label's place in the lower half, the spandrel label's in the upper (R33, SP1).
                    if (slots is not null && BitConverter.ToInt64(slots[5].Bytes) is var label5)
                    {
                        if ((label5 & 0xFFFFFFFF) is var pier && pier > 0 && pier <= piers.Count) words.AddRange(["PIER", Q(piers[(int)pier - 1])]);
                        if ((label5 >> 32) is var spandrel && spandrel > 0 && spandrel <= spandrels.Count) words.AddRange(["SPANDREL", Q(spandrels[(int)spandrel - 1])]);
                    }
                    if (Child(f, "S_FrameAutoMesh") is { } mesh && I(mesh, 0) != 0)
                    {
                        words.AddRange(["AUTOMESH", Q("YES"), "MESHATINTERSECTIONS", Q("YES")]);
                        // A least number of segments: field 3 the flag, field 5 the number (MESHMINSEGMENTS "YES"
                        // MINMESHSEGMENTS 4 in ETABS 23.2's .e2k of the big test's frame 1140).
                        if (I(mesh, 3) == 1) words.AddRange(["MESHMINSEGMENTS", Q("YES"), "MINMESHSEGMENTS", Whole(I(mesh, 5))]);
                    }
                    if (EdbEdits.InFloorMesh(f) is { } inMesh) words.AddRange([AssignTables.FloorMeshWord, Q(inMesh ? "Yes" : "No")]);
                    if (EdbEdits.NonprismaticParameters(f) is var (clear, start) && clear != 0) words.AddRange(["NPCLEARLENGTH", N(clear), "NPSTARTRD", N(start)]);
                    switch (f.Field("ColumnSplice")!.Number)
                    {
                        case 2: words.AddRange(["COLSPLICEOVERWRITE", Q("None")]); break;
                        case 3: words.AddRange(["COLSPLICEOVERWRITE", Q("At Height"), "COLSPLICEHEIGHT", N(f.Field("ColumnSpliceHeight")!.Double)]); break;
                    }
                    // A user rebar ratio for creep: FrameRebarRatio field 5 is 1, the ratio the first of field 22.
                    if (f.Field("RebarRatio") is { Class: "FrameRebarRatio" } creep && I(creep, 5) == 1 && List(creep, 22) is { Count: > 0 } ratios)
                        words.AddRange(["REBARRATIOUSER", N(ratios[0].Double)]);
                }
                // ETABS 23.2 keeps a frame's line spring as the 1-based place of its property in field 25 (FINALSAVES FS20).
                if (f.Format is var fof && fof is >= 14 and <= 17 && I(f, 25) is var lspring && lspring > 0) words.AddRange(["SPRINGPROP", Q(Name(SpringNames("Unknown8"), lspring))]);
                Line([.. words]);
                // Local with offsets of 0 (system -1, as SetInsertionPoint leaves it); joint offsets that are not 0, Global (A02 of request 18) or
                // Local (AS1a), are the Insertion Point row.
                if (Child(f, "FrameOffset") is { } offset && offset.Items![8].Number != 1 && EdbEdits.FrameOffsetsOf(f) is null) Line("LINEASSIGN", Q(LineName(f)), Q(Story(f.Field("Story")!.Number)), "OFFSETSYS", "LOCAL");
            }
            // A beam's connection type, on lines of its own after every frame's, as ETABS's own .e2k has it (EdbEdits.MomentBeam.cs).
            foreach (var f in frames)
                if (EdbEdits.MomentBeamOf(f) is { } type)
                {
                    var words = new LineAssign { Tables = new() { [MomentBeam.Table] = [type.Row()] } };
                    MomentBeam.PutWords(words);
                    Line(["LINEASSIGN", Q(LineName(f)), Q(Story(f.Field("Story")!.Number)), .. words.Extra.SelectMany(l => l)]);
                }
        }

        bool SafeFile => program.Trim() == "SAFE";
        List<string> SpringNames(string list) => s2.Field(list)?.Items?.Select(x => x.Field("Name")?.Text ?? "").ToList() ?? [];

        static readonly string[] AreaModifierWords = ["PROPMODF11", "PROPMODF22", "PROPMODF12", "PROPMODM11", "PROPMODM22", "PROPMODM12", "PROPMODV13", "PROPMODV23", "PROPMODM", "PROPMODW"];

        // A floor edge's curve, as ETABS 23.2 writes it under $ AREA CURVE DATA (G05, 2026-12-14): EDGENUM k (from corner k
        // to k + 1), then the curve's type and points as a frame's (LineCurves).
        void AreaCurves()
        {
            static string? Type(Value c) => c.Items![0].Number switch { 1 => "Circular Curve", 2 => "Multilinear Curve", 3 when c.Items[1].Number == 0 && c.Items[2].Number == 0 => "Bezier Curve", 4 => "Spline Curve", _ => null };
            var any = false;
            foreach (var s in shells4)
            {
                var edges = s.Field("Curves")?.Items ?? s.Items![EdbEdits.ShellCurvesField].Items ?? [];
                for (var e = 0; e < Math.Min(edges.Count, s.Field("NumPoints")!.Number); e++)
                {
                    var cv = edges[e];
                    if (cv.Items is not { Count: > 6 } c || c[0].Number == 0 || Type(cv) is not { } type || c[3].Number < 3 || c[4].Items?.Count != c[3].Number) continue;
                    if (!any) { Heading("AREA CURVE DATA"); any = true; }
                    var n = (int)c[3].Number;
                    string[] head = ["AREACURVEDATA", Q(AreaName(s)), Q(Story(s.Field("Story")!.Number)), "EDGENUM", (e + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)];
                    Line([.. head, "CURVETYPE", Q(type), "NUMCURVEPTS", n.ToString(System.Globalization.CultureInfo.InvariantCulture), .. type == "Spline Curve" ? new[] { "TENSION", N(EdbEdits.CurveTension(cv)) } : []]);
                    for (var p = 0; p < n; p++)
                        Line([.. head, "POINT", (p + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "GLOBALX", N(c[4].Items![p].Double), "GLOBALY", N(c[5].Items![p].Double), "GLOBALZ", N(c[6].Items![p].Double)]);
                }
            }
        }

        // A floor's user mesh (its field before NumMeshPoints 1, then the points and quads), as ETABS 23.2 writes it right
        // under the floor's AREAASSIGN line in $ AREA ASSIGNS (G04, Ultimate 2026-12-14): NUMPOINTS/NUMQUADS, then POINT k x
        // y z and QUAD k a b c d. Under a heading of its own the .e2k reader kept the lines as text, so the save after a
        // merge found the mesh only in the Engine and refused every later case (every-option run on 00-base, 2026-12-15).
        void AreaUserMesh(Value s)
        {
            var c = s.Items!.FindIndex(v => v.Name == "NumMeshPoints");
            if (c < 1 || s.Items[c - 1].Number != 1 || s.Items[c + 1].Items is not { Count: > 0 } pts) return;
            static string W(long n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var quads = s.Items[c + 3].Items ?? [];
            string[] head = ["AREAUSERMESH", Q(AreaName(s)), Q(Story(s.Field("Story")!.Number))];
            Line([.. head, "NUMPOINTS", W(pts.Count), "NUMQUADS", W(quads.Count)]);
            for (var k = 0; k < pts.Count; k++)
                Line([.. head, "POINT", W(k + 1), N(pts[k].Items![0].Double), N(pts[k].Items![1].Double), N(pts[k].Items![2].Double)]);
            for (var k = 0; k < quads.Count; k++)
                Line([.. head, "QUAD", W(k + 1), .. quads[k].Items!.Select(q => W(q.Number))]);
        }

        void AreaAssigns()
        {
            Heading("AREA ASSIGNS");
            foreach (var s in shells4)
            {
                var words = new List<string> { "AREAASSIGN", Q(AreaName(s)), Q(Story(s.Field("Story")!.Number)) };
                if (s.Field("Opening")!.Number != 0) { Line([.. words, "OPENING", Q("Yes")]); continue; }
                // A null area with no section (Auto Draw Cladding's panels): SECTION "None" and no mesh or restraint words, as
                // ETABS 23.2 writes A1 to A11 in E1's .e2k (pc-captures/tonight, 2026-12-14).
                var none = s.Field("BayList")!.Number == 4 && s.Field("Section")!.Number == 0;
                words.AddRange(["SECTION", Q(none ? "None" : Name(shells, s.Field("Section")!.Number))]);
                // Stiffness modifiers (ShellModifier "Values": f11 f22 f12 m11 m22 m12 v13 v23 mass weight), those not 1.
                if (s.Field("Modifiers") is { Class: "ShellModifier" } modifier && modifier.Field("Values")?.Items is { } mods)
                    for (var i = 0; i < mods.Count && i < AreaModifierWords.Length; i++)
                        if (mods[i].Double != 1) words.AddRange([AreaModifierWords[i], N(mods[i].Double)]);
                // SAFE 20.1 keeps an area's spring as the 1-based place of its property in field 32 (safe20-edits4/02).
                if (s.Format is >= 26 and <= 30 && I(s, 32) is var aspring && aspring > 0) words.AddRange(["SPRINGPROP", Q(Name(SpringNames("AreaSprings"), aspring))]);
                if (s.Field("Pier")!.Number is var pier && pier > 0) words.AddRange(["PIER", Q(Name(piers, pier))]);
                // A wall's spandrel label: the number after the pier's (EdbEdits.SetAreaSpandrel).
                if (I(s, s.Items!.IndexOf(s.Field("Pier")!) + 1) is var band && band > 0 && band <= spandrels.Count) words.AddRange(["SPANDREL", Q(spandrels[(int)band - 1])]);
                if (s.Field("Diaphragm")!.Number is var d && d > 0) words.AddRange(["DIAPH", Q(Name(diaphragms, d))]);
                var angle = s.Field("Angle")!.Double;
                if (angle != 0) words.AddRange(["ANG", N(angle)]);
                var wall = s.Field("BayList")!.Number == 1;
                // A wall's mesh is WallMesh: -2 auto, -1 auto into MESHVERT (field 50) by MESHHORIZ (field 49) (edits3/125), else
                // default. A floor's is field 40: 0 default, -2 no auto mesh (edits3/123), -3 N1 x N2 with N1 and N2 in fields 46
                // and 47 (tables-b b1), -4 auto at beams (field 41) and walls (field 42) with a largest size (field 45) when
                // field 44 is 1 (ao-1, ETABS 20.2's default model); 5, a floor from before these options, writes none. Field 52
                // is the floor's Add Restraints tick (b1 and b2 differ in that one byte); a wall is always "Yes" (Model-A,
                // FIXED05). Table-reading thread 2026-12-04, ETABS 23.2. Shell format 26 (Model-C, first made in ETABS 19.1) has one
                // byte fewer after WallMesh: it has no Add Restraints byte, and ETABS reads all its floors as "Yes" (its
                // tables and .e2k, and its 23.2 save sets the byte to 1 on every floor).
                string Whole(int field) => I(s, field).ToString(CultureInfo.InvariantCulture);
                var wallMesh = s.Field("WallMesh")!.Number;
                if (none) { }
                else if (wallMesh == -2) words.AddRange(["OBJMESHTYPE", Q("AUTOMESH")]);
                else if (wall && wallMesh == -1) words.AddRange(["OBJMESHTYPE", Q("AUTOMESH"), "MESHVERT", Whole(50), "MESHHORIZ", Whole(49)]);
                else if (wall) words.AddRange(["OBJMESHTYPE", Q("DEFAULT")]);
                else switch (I(s, 40))
                {
                    case 0 or 4: words.AddRange(["OBJMESHTYPE", Q("DEFAULT")]); break; // 4: a deck's default as the program worked it out (2026-12-31)
                    case -2: words.AddRange(["OBJMESHTYPE", Q("NOAUTOMESH")]); break;
                    case -3: words.AddRange(["OBJMESHTYPE", Q("MESHN1XN2"), "MESHFLOORN1", Whole(46), "MESHFLOORN2", Whole(47)]); break;
                    case -4:
                        words.AddRange(["OBJMESHTYPE", Q("AUTOMESH")]);
                        if (I(s, 41) != 0) words.AddRange(["MESHAT", Q("BEAMS")]);
                        if (I(s, 42) != 0) words.AddRange(["MESHAT", Q("WALLS")]);
                        if (I(s, 43) != 0) words.AddRange(["MESHAT", Q("GRIDS")]); // by its place after the walls (the form's order), ticked in SAFE's RC-PN, 2026-12-23
                        if (I(s, 44) != 0) words.AddRange(["MAXMESHSIZE", N(D(s, 45))]);
                        break;
                }
                if (!none) words.AddRange(["ADDRESTRAINT", Q(s.Format < 28 || I(s, wall && !SafeFile ? 51 : 52) != 0 || wall && SafeFile ? "Yes" : "No")]);
                // A wall's user rebar ratio for creep: ShellRebarRatio field 6 is 1, the ratio the first of field 31
                // (REBARRATIOUSER 0.004 after ADDRESTRAINT in ETABS 23.2's .e2k, wall 240 of the big test, 2026-12-05).
                if (s.Field("RebarRatio") is { Class: "ShellRebarRatio" } wallRatio && I(wallRatio, 6) == 1 && List(wallRatio, 31) is { Count: > 0 } wr)
                    words.AddRange(["REBARRATIOUSER", N(wr[0].Double)]);
                words.AddRange(["CARDINALPOINT", Q(s.Field("InsertionTop")!.Number switch { > 0 => "TOP", 0 => "MIDDLE", _ => "BOTTOM" }), "TRANSFORMSTIFFNESSFOROFFSETS", Q(I(s, s.Items.IndexOf(s.Field("InsertionTop")!) + 3) == 1 ? "Yes" : "No")]);
                Line([.. words]);
                AreaUserMesh(s);
            }
        }

        // 5: global Y (T03 of the big test, 2026-12-06). 10: gravity on a frame as SAFE 20.1 keeps it (its own save of a
        // line load drawn on a beam, Ehab 2026-12-06; SAFE keeps gravity on an area as 6, as ETABS does).
        // AS1a (2026-12-23) has a load in each: 4 X, 5 Y, 6 gravity, and projected 7 X, 8 Y, 9 gravity.
        string? Direction(long dir) => dir switch { 1 => "1", 2 => "2", 3 => "3", 4 => "X", 5 => "Y", 6 => "GRAV", 7 => "XPROJ", 8 => "YPROJ", 9 => "GRAVPROJ", 10 when program.Trim() == "SAFE" => "GRAV", _ => null };

        void FrameLoads()
        {
            Heading("FRAME OBJECT LOADS");
            foreach (var f in frames)
            {
                var (line, story) = (Q(LineName(f)), Q(Story(f.Field("Story")!.Number)));
                foreach (var l in Children(f, "TemperatureLoad"))
                    Line(["LINELOAD", line, story, "TYPE", Q("TEMP"), "LC", Q(Name(patterns, l.Field("LoadPattern")!.Number)), .. TemperatureWords(l)]);
                // Point loads (FrameConcentratedLoad): a force or moment, its direction, relative distance and value.
                foreach (var l in Children(f, "FrameConcentratedLoad"))
                {
                    var dir = Direction(l.Field("Dir")!.Number);
                    if (dir is null) continue;
                    var moment = l.Field("ForceOrMoment")!.Number == 2;
                    Line("LINELOAD", line, story, "TYPE", Q(moment ? "POINTM" : "POINTF"), "DIR", Q(dir), "LC", Q(Name(patterns, l.Field("LoadPattern")!.Number)),
                        moment ? "MVAL" : "FVAL", N(l.Field("Value")!.Double), "RDIST", N(l.Field("RelDist")!.Double));
                }
                // Open structure wind of the user's: the ice thickness in the eight bytes that end on the fourth field's
                // byte, field 4 0 for a user coefficient in field 5 (ETABS 23.2: ICETHICKNESS 0.01 CF 1.6).
                if (f.Field("Wind") is { Class: "WindOverwrite" } wind && wind.Items is { Count: 6 } w && w[0].Number is 0 or 1 && w[1].Kind == Kind.Double && w[2].Kind == Kind.Int32 && w[3].Kind == Kind.Byte)
                {
                    var block = w[1].Bytes.Concat(BitConverter.GetBytes((int)w[2].Number)).Append((byte)w[3].Number).ToArray();
                    var ice = BitConverter.ToDouble(block, 5);
                    if (ice != 0 || w[4].Number == 0 || w[0].Number == 0)
                    {
                        var words = new List<string> { "LINELOAD", line, story, "TYPE", Q("OPENSTRUCTWIND") };
                        if (w[0].Number == 0) words.AddRange(["ELMLOADEDBYWIND", Q("NO")]); // B2 of T18 (NPZ5, 2026-12-31)
                        if (ice != 0) words.AddRange(["ICETHICKNESS", N(ice)]);
                        if (w[4].Number == 0) words.AddRange(["CF", N(w[5].Double)]);
                        Line([.. words]);
                    }
                }
                foreach (var l in Children(f, "FrameDistributedLoad"))
                {
                    var dir = Direction(l.Field("Dir")!.Number);
                    if (dir is null) continue;
                    var moment = l.Field("ForceOrMoment")!.Number == 2;
                    var lc = Q(Name(patterns, l.Field("LoadPattern")!.Number));
                    if (I(l, 7) != 0)
                        Line("LINELOAD", line, story, "TYPE", Q(moment ? "UNIFM" : "UNIFF"), "DIR", Q(dir), "LC", lc, moment ? "MVAL" : "FVAL", N(l.Field("FStart")!.Double));
                    else
                        Line("LINELOAD", line, story, "TYPE", Q(moment ? "TRAPM" : "TRAPF"), "DIR", Q(dir), "LC", lc, moment ? "MSTART" : "FSTART", N(l.Field("FStart")!.Double),
                            moment ? "MEND" : "FEND", N(l.Field("FEnd")!.Double), "RDSTART", N(l.Field("RDStart")!.Double), "RDEND", N(l.Field("RDEnd")!.Double));
                }
            }
        }

        // SAFE keeps the change at the top and at the bottom (EdbSave.SafeTemperatures.cs), ETABS one temperature.
        List<string> TemperatureWords(Value l) => (Safe20 || Safe227) && l.Format == 2 && SafeTopAndBottom(l) is var (top, bottom)
            ? EdbSave.SafeTemperatureWords(top, bottom) : ["T", N(l.Field("T")!.Double)];

        void ShellLoads()
        {
            Heading("SHELL OBJECT LOADS");
            foreach (var s in shells4)
            {
                var (area, story) = (Q(AreaName(s)), Q(Story(s.Field("Story")!.Number)));
                if (LoadSet(s) is var set && set > 0)
                    Line("AREALOAD", area, story, "TYPE", Q("UNIFLOADSET"), Q(Name(loadSets, set)));
                foreach (var l in Children(s, "ShellTemperatureLoad"))
                    Line(["AREALOAD", area, story, "TYPE", Q("TEMP"), "LC", Q(Name(patterns, l.Field("LoadPattern")!.Number)), .. TemperatureWords(l)]);
                foreach (var l in Children(s, "ShellUniformLoad"))
                    if (Direction(l.Field("Dir")!.Number) is { } dir)
                        Line("AREALOAD", area, story, "TYPE", Q("UNIFF"), "DIR", Q(dir), "LC", Q(Name(patterns, l.Field("LoadPattern")!.Number)), "FVAL", N(l.Field("Load")!.Double));
                foreach (var l in Children(s, "ShellNonUniformLoad"))
                    if (Direction(l.Field("Dir")!.Number) is { } dir)
                        Line("AREALOAD", area, story, "TYPE", Q("NONUNIF"), "DIR", Q(dir), "LC", Q(Name(patterns, l.Field("LoadPattern")!.Number)),
                            "A", N(l.Field("A")!.Double), "B", N(l.Field("B")!.Double), "C", N(l.Field("C")!.Double), "D", N(l.Field("D")!.Double),
                            "RESTRICTION", Q(Restriction(l.Field("Restriction")!.Number)));
                foreach (var l in Children(s, "ShellWindPressureLoad"))
                    Line("AREALOAD", area, story, "TYPE", Q("WINDPRESS"), "WINDWARD", Q(l.Field("Windward")!.Number == 1 ? "YES" : "NO"), "LC", Q(Name(patterns, l.Field("LoadPattern")!.Number)), "CP", N(l.Field("Cp")!.Double));
            }
        }

        /// <summary>A non-uniform load's restriction as the program's text file names it: 0 All, 1 Zero Negative (floor F1's
        /// Live load in the tables-a capture, 2026-12-04). Any other value keeps its number until a file shows its name.</summary>
        static string Restriction(long value) => value switch { 0 => "All", 1 => "Zero Negative", _ => "Restriction" + value };

        /// <summary>The shell uniform load set assigned to a shell, 1-based (0 none): four bytes after the wall hinge from
        /// format 28; in format 26 (19.x) the last byte of the record the layouts read as the shell's hinge, with the
        /// bytes after it 0 (learnt from Model-C, whose sets are 30 to 32).</summary>
        static long LoadSet(Value shell)
        {
            if (shell.Field("LoadSet") is { } first)
            {
                var at = shell.Items!.IndexOf(first);
                return BitConverter.ToInt32(Bytes([.. shell.Items.GetRange(at, 4)]));
            }
            if (shell.Field("Hinge") is { Class: "FrameHingeAssign", Format: 1 } hinge)
            {
                var at = shell.Items!.IndexOf(hinge);
                if (shell.Items[at + 1].Class is null && shell.Items[at + 2].Number == 0 && shell.Items[at + 3].Number == 0) return hinge.Items![4].Number;
            }
            return 0;
        }

        /// <summary>Developed elevations (section 9), the project information (section 1) and the log (section 11).</summary>
        void Tail()
        {
            // The dimension lines' grid system: the first one in every file seen (G1 in tables-a, the edit series and the
            // analysis-options saves, 2026-12-04). Which field picks another is not proven, so it is the first system.
            Heading("DIMENSION LINES");
            if (Records(s1, 35).FirstOrDefault() is { } grid) Line("DIMLINE", "DEFAULTSYSTEM", grid.Field("Name")!.Text);
            // The dimension lines themselves (DimensionLine@2, section 4's fifth list): the measured points and where the
            // line is drawn, in the Engine's DIMLINE words. ETABS 23.2's .$et of the small sample leaves its four out; they
            // are given here so the Engine sees, keeps and deletes them (Ehab 2026-12-07, every-command bug 3).
            if (s4?.Items is { Count: > EdbDimensionLines.ListIndex })
                foreach (var d in Records(s4, EdbDimensionLines.ListIndex).Where(EdbDimensionLines.Proven))
                    Line(["DIMLINE", .. EdbDimensionLines.Words(d)]);
            Heading("DEVELOPED ELEVATIONS");
            foreach (var e in S9?.Items?.Where(v => v.Kind == Kind.List && v.Items is not null).SelectMany(v => v.Items!).Where(v => v.Class == "DevelopedElevation") ?? [])
            {
                var x = List(e, 6); var y = List(e, 7);
                var points = Enumerable.Range(0, Math.Min(x.Count, y.Count)).Select(i => Single(x[i].Double) + "  " + Single(y[i].Double));
                Line("ELEVATION", Q(e.Field("Name")!.Text), "PTCOORDS", Q(string.Join("    ", points)));
            }
            Heading("TABLE SETS");
            Heading("PROJECT INFORMATION");
            var info = Record(s1, 2);
            var words = new List<string> { "PROJECTINFO" };
            // The fields in the order of ETABS 23.2's E8-1 export (2026-12-14): 1 Client Name, 2 Project Name, Title1
            // Company Name, 6 Engineer, Title2 Model Name, 10 Model Description; each only when it has a value.
            foreach (var (place, word) in new[] { ("1", "CLIENTNAME"), ("2", "PROJECTNAME"), ("Title1", "COMPANYNAME"), ("6", "ENGINEER"), ("Title2", "MODELNAME"), ("10", "MODELDESCRIPTION") })
                if (Text(place.Length > 2 ? info.Field(place) : info.Items is { } items && int.Parse(place) < items.Count ? items[int.Parse(place)] : null) is { } value) words.AddRange([word, Q(value)]);
            if (words.Count > 1) Line([.. words]);
            if (S11?.Items is [{ Kind: Kind.Text } log, ..] && log.Bytes.Length > 0)
            {
                Heading("LOG");
                Line("STARTCOMMENTS");
                foreach (var l in log.Text.Replace("\r\n", "\n").Split('\n')) text.Append(l).Append("\r\n");
                Line("ENDCOMMENTS");
                Line("END");
            }
        }

        /// <summary>A number as the program writes those inside a quoted list: the shortest text of the nearest single.</summary>
        static string Single(double v) => v == 0 ? "0" : ((float)v).ToString("R", CultureInfo.InvariantCulture);

        /// <summary>The first record of a class among an object's fields (not inside lists).</summary>
        static Value? Child(Value v, string cls) => v.Items!.FirstOrDefault(x => x.Class == cls);

        /// <summary>The records of a class in an object's top-level lists.</summary>
        static IEnumerable<Value> Children(Value v, string cls) =>
            v.Items!.Where(x => x.Kind is Kind.List && x.Items is not null).SelectMany(x => x.Items!).Where(x => x.Class == cls);

        static string Whole(long n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
