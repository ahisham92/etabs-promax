using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>What an exported .e2k says of one definition of the .EDB besides the Engine's own lines (FileWordsText). The change is to the lines of <paramref name="Kind"/> and
/// <paramref name="Name"/> that have the word <paramref name="Having"/> ("" for every one, "!TYPE" for those without the word TYPE), with that value when one is given: they take the words <paramref name="Set"/> (one without a value goes), or
/// <paramref name="Instead"/> stands in their place; <paramref name="After"/> follows the definition's last line. A kind that starts with $ is the heading of a section, whose end <paramref name="After"/> goes to (named "?", only where the text has that section); the kind - takes the line of these words out. Without a kind, <paramref name="Name"/> only says what the text leaves out.</summary>
public sealed record TextChange(string Kind, string Name, string Having = "", string? HavingValue = null, IReadOnlyList<(string Word, string? Value)>? Set = null, IReadOnlyList<string>? Instead = null, IReadOnlyList<string>? After = null);

public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        /// <summary>What ETABS 23.2 writes of these definitions and the Engine's model does not follow, place by place from ETABS's own .e2k beside its own .EDB (162 pairs,
        /// 2026-12-31): the nonlinear values of links, General, filled tube and encased sections, masonry, material damping, direct integration histories, Ritz targets, composite walls and
        /// spandrels over several stories. For an exported .e2k only, like the words of PutDefinitionWords.</summary>
        internal void PutTextChanges(StructuralModel m)
        {
            if (SafeFile) return;
            var all = new List<TextChange>();
            foreach (var v in Records(s2, 0)) MaterialText(v, all);
            var joist = "";
            foreach (var f in Records(s2, 2).Where(f => f.Format >= 18)) FrameText(f, all, ref joist);
            foreach (var v in Records(s2, 8))
                // A composite wall's text has the property's own thickness beside the one of its concrete and plates together (IU CW1: 400 and 420).
                if (v.Field("CompositeWall") is { Items.Count: > 1 } && v.Items is { Count: > 41 } && D(v, 41) > 0)
                    all.Add(new("SHELLPROP", v.Field("Name")!.Text!, "MODELINGTYPE", "Composite", [("WALLTHICKNESS", N(D(v, 41)))]));
            foreach (var l in Records(s2, 9)) LinkText(l, all);
            foreach (var c in Records(s6, 3)) CaseText(c, all);
            foreach (var p in s8.Items!.Where(v => v.Items is not null).SelectMany(v => v.Items!).Where(v => v.Class == "WallSpandrel" && v.Items is { Count: > 3 } && I(v, 3) != 0))
                all.Add(new("SPANDRELNAME", p.Field("Name")!.Text!, Set: [("MULTISTORY", Q("Yes"))]));
            var openings = new List<string>();
            // The web openings of a composite beam (OW01 of PREFS2): their number, then one line each.
            foreach (var f in s4 is null ? [] : Records(s4, 1))
                if (f.Field("CoreBraceBRB") is { Items.Count: > 2 } web && web.Field("WebOpenings")?.Items?.SelectMany(v => v.Class is null ? v.Items ?? [] : [v]).Where(v => v is { Class: "S_WebOpening", Items.Count: > 10 }).ToList() is { Count: > 0 } holes)
                {
                    string[] head = ["LINEASSIGN", Q(LineName(f)), Q(Story(f.Field("Story")!.Number))];
                    openings.Add(TextLine([.. head, "NUMBEROPENINGS", N(holes.Count)]));
                    openings.AddRange(holes.Select((h, k) => TextLine([.. head, "OPENINGNUM", N(k + 1), "RLOC", N(D(h, 2)), "ECCENTRICITY", N(D(h, 5)), "ISCIRCULAR", Q(I(h, 6) != 0 ? "Yes" : "No"),
                        "LENGTH", N(D(h, 3)), "HEIGHT", N(D(h, 4)), "ISREINFORCED", Q(I(h, 7) != 0 ? "Yes" : "No"), "REINFWIDTH", N(D(h, 10)), "REINFTHICKNESS", N(D(h, 9))])));
                }
            // The offsets of an area's corners: the system, then a line per corner that has any (F06, 2026-12-31).
            var offsets = new List<string>();
            foreach (var shell in s4 is null ? [] : Records(s4, 2))
                if (EdbEdits.AreaOffsetsOf(shell) is { Offsets: { Count: > 0 } corners } given)
                {
                    string[] head = [Q(AreaName(shell)), Q(Story(shell.Field("Story")!.Number))];
                    offsets.Add(TextLine(["AREAJOINTOFFSETCSYS", .. head, Q(given.Local ? "Local" : "Global")]));
                    offsets.AddRange(corners.Select(c => TextLine(["AREAJOINTOFFSETDATA", .. head, N(c.Key), .. c.Value.Select(v => N(v))])));
                }
            if (offsets.Count > 0) all.Add(new("$ " + E2kSections.AreaAssigns, "", After: offsets));
            // The program's own group All has no line of its own, only the designs it is for (Q05, 2026-12-31).
            if (AllRecords(s7).FirstOrDefault(r => r.Class == "Group" && r.Field("Name")?.Text is { } g && g.Equals("All", StringComparison.OrdinalIgnoreCase)) is { } whole)
            {
                var uses = new[] { ("SteelDesign", "STEELDESIGN"), ("ConcreteDesign", "CONCRETEDESIGN"), ("CompositeDesign", "COMPOSITEDESIGN") }
                    .Where(u => whole.Field(u.Item1) is { Number: not 0 }).Select(u => TextLine(["GROUP", Q("All"), u.Item2])).ToList();
                if (uses.Count > 0) all.Add(new("$ GROUPS", "", After: uses));
            }
            if (openings.Count > 0) all.Add(new("$ " + E2kSections.LineAssigns, "", After: openings));
            if (UserJoints.Count > 0) all.Add(new("$ " + E2kSections.PointAssigns, "", After: UserJoints));
            // A composite beam's effective width as ETABS works it out: left unsaid beside the beam's other overwrites, ETABS reads the text as one beam each side (DS04, 2026-12-31).
            var widths = (s4 is null ? [] : Records(s4, 1)).Where(f => EdbEdits.CompositeOverwriteOf(s8, f, false)?.Field("NeffCondition")?.Number == 1)
                .Select(f => TextLine(["COMPOSITEDATA", Q(LineName(f)), Q(Story(f.Field("Story")!.Number)), "NEFFPROGCALC", Q("YES")])).ToList();
            if (widths.Count > 0) all.Add(new("$ COMPOSITE DESIGN OVERWRITES", "?", After: widths));
            // The dimension lines ETABS draws itself from the grids and stories: ETABS's text leaves them out, and one read from a text stands beside its own.
            if (s4?.Items is { Count: > EdbDimensionLines.ListIndex })
            {
                all.AddRange(Records(s4, EdbDimensionLines.ListIndex).Where(d => EdbDimensionLines.Proven(d) && I(d, 6) == 1).Select(d => new TextChange("-", string.Join(" ", EdbDimensionLines.Words(d).Prepend("DIMLINE")))));
                // A model that has none of them (OW39, a blank one with a grid) has no line that picks their grid system either (2026-12-31).
                if (Records(s4, EdbDimensionLines.ListIndex).Count == 0 && Records(s1, 35).FirstOrDefault() is { } grid) all.Add(new("-", $"DIMLINE DEFAULTSYSTEM {grid.Field("Name")!.Text}"));
            }
            m.TextChanges = all.Count > 0 ? all : null;
        }

        static string TextLine(IEnumerable<string> words)
        {
            var w = words.ToList();
            return "  " + string.Join("  ", w.Take(2)) + "  " + string.Join(" ", w.Skip(2));
        }

        void MaterialText(Value v, List<TextChange> all)
        {
            var name = v.Field("Name")!.Text!;
            var after = new List<string>();
            if (v.Field("Damping") is { Items.Count: > 2 } d && (D(d, 1) != 0 || D(d, 2) != 0))
            {
                string[] viscous = ["MASSCOEFF", N(D(d, 1)), "STIFFCOEFF", N(D(d, 2))];
                if (D(d, 0) != 0) all.Add(new("MATERIAL", name, "MODALRATIO", Set: [(viscous[0], viscous[1]), (viscous[2], viscous[3])]));
                else after.Add(TextLine(["MATERIAL", Q(name), .. viscous]));
            }
            // A masonry's strength and curve (MAS1 of the composite walls model).
            if (I(v, 5) == 8 && v.Field("Masonry") is { Items.Count: > 7 } b && b.Items[7].Items is not null)
            {
                after.Add(TextLine(["MATERIAL", Q(name), "FM", N(D(b, 0))]));
                var user = I(b, 1) != 1;
                after.Add(TextLine(["MATERIAL", Q(name), "HYSTYPE", Q(Word(HysTypes, I(b, 2))), .. I(b, 2) == 4 && b.Items[3].Items is not null ? ["ENERGYDEGFACT", N(D(b.Items[3], 7))] : Array.Empty<string>(), "SSTYPE", Q(user ? "User" : "Simple"),
                    .. user ? Array.Empty<string>() : ["STRAINATFM", N(D(b, 4)), "STRAINATULTIMATE", N(D(b, 5)), "FINALSLOPE", N(D(b, 6))], .. Acceptance(b.Items[7])]));
                if (v.Field("SSCurve2") is { Items: not null } curve)
                {
                    var (strain, stress, ids) = (curve.Field("Strain")!.Items ?? [], curve.Field("Stress")!.Items ?? [], curve.Items[3].Items ?? []);
                    for (var i = 0; i < strain.Count && i < stress.Count; i++)
                        after.Add(TextLine(["MATERIAL", Q(name), "STRAIN", N(strain[i].Double), "STRESS", N(stress[i].Double), .. i < ids.Count && ids[i].Number is var id && id != 0 ? ["POINTID", Q((id < 0 ? "-" : "") + (char)('A' + Math.Abs(id) - 1))] : Array.Empty<string>()]));
                }
            }
            if (after.Count > 0) all.Add(new("MATERIAL", name, After: after));
        }

        /// <summary>The words of a General section after its material and shape, each with its place in the record of ETABS 23.2 (SDTURN's and the one-step sections' own text).</summary>
        static readonly (string Word, int At)[] GeneralWords =
        [
            ("D", 12), ("B", 13), ("AREA", 33), ("AS2", 39), ("AS3", 40), ("I33", 36), ("I22", 37), ("S33POS", 41), ("S33NEG", 42), ("S22POS", 43), ("S22NEG", 44), ("R33", 47), ("R22", 48), ("Z33", 45), ("Z22", 46), ("TORSION", 35),
        ];
        static readonly (string Word, int At)[] GeneralOffsets = [("OFFSETCG3", 27), ("OFFSETCG2", 28), ("OFFSETPNA3", 29), ("OFFSETPNA2", 30), ("OFFSETSC3", 31), ("OFFSETSC2", 32)];

        void FrameText(Value f, List<TextChange> all, ref string joist)
        {
            var name = f.Field("Name")!.Text!;
            var shape = f.Field("Shape")!.Number;
            string[] head = ["FRAMESECTION", Q(name), "MATERIAL", Q(Material(I(f, 6))), "SHAPE"];
            string[] size = ["D", N(D(f, 12)), "B", N(D(f, 13))];
            // Bars round a ring have no legs of ties to count: ETABS leaves both words out.
            if (shape == 8 && f.Field("Concrete") is { Items.Count: > 13 } ring && I(ring, 3) == 1 && I(ring, 10) == 2) all.Add(new("CONCRETESECTION", name, Set: [("NUMCONFINEBARS3", null), ("NUMCONFINEBARS2", null)]));
            string[] notional = f.Field("TimeDependent") is { Items: not null } td && td.Items[0].Number == 1 ? ["NOTIONALUSERVALUE", N(NotionalSize(td))] : [];
            void Say(params string[] words) => all.Add(new("FRAMESECTION", name, "SHAPE", Instead: [TextLine([.. head, .. words, .. notional])]));
            if (Text(f.Field("FileSection")) is { } fromFile && !(shape is 8 or 9 && fromFile == name))
            {
                if (shape == 15) all.Add(new("FRAMESECTION", name, "SHAPE", Set: [("JOISTSHAPE", Q(fromFile)), .. Text(f.Field("LibraryFile")) is { } file ? new[] { ("FILE", (string?)Q(file)) } : []]));
                return;
            }
            bool Steel() => MaterialType(I(f, 6)) != 2;
            void Profile(string word, string? apart = null) => Say([Q(word), .. size, "TF", N(D(f, 14)), "TW", N(D(f, 15)), .. apart is not null ? [apart, N(D(f, 19))] : Array.Empty<string>(), .. D(f, 20) != 0 ? ["R", N(D(f, 20))] : Array.Empty<string>(),
                .. EdbEdits.MirrorsOf(f).Two ? ["MIRROR2", Q("Yes")] : Array.Empty<string>(), .. EdbEdits.MirrorsOf(f).Three ? ["MIRROR3", Q("Yes")] : Array.Empty<string>()]);
            switch (shape)
            {
                case EdbEdits.GeneralShape when SdLines(f) is null:
                    Say([Q("General"), .. GeneralWords.SelectMany(w => new[] { w.Word, N(D(f, w.At)) }), .. GeneralOffsets.Where(w => D(f, w.At) != 0).SelectMany(w => new[] { w.Word, N(D(f, w.At)) })]);
                    break;
                case 27:
                    Say([Q("Filled Steel Tube"), .. size, "TF", N(D(f, 14)), "TW", N(D(f, 15)), .. D(f, 20) != 0 ? ["R", N(D(f, 20))] : Array.Empty<string>(), .. I(f, 86) > 0 ? ["FILLMATERIAL", Q(Material(I(f, 86)))] : Array.Empty<string>()]);
                    break;
                case 29:
                    Say([Q("Concrete Encasement Rectangle"), .. size, .. I(f, 87) > 0 ? ["ENCASEMENTMATERIAL", Q(Material(I(f, 87)))] : Array.Empty<string>()]);
                    Embedded(f, name, all);
                    break;
                case 28: Say([Q("Filled Steel Pipe"), "D", N(D(f, 12)), "T", N(D(f, 15)), .. I(f, 86) > 0 ? ["FILLMATERIAL", Q(Material(I(f, 86)))] : Array.Empty<string>()]); break;
                case 30:
                    Say([Q("Concrete Encasement Circle"), "D", N(D(f, 12)), .. I(f, 87) > 0 ? ["ENCASEMENTMATERIAL", Q(Material(I(f, 87)))] : Array.Empty<string>()]);
                    Embedded(f, name, all);
                    break;
                // The shapes of ETABS's own forms, each made in it with its own sizes and saved both ways (SHAPES, 2026-12-31).
                case 2 when Steel(): Profile("Steel Channel"); break;
                case 3 when Steel(): Profile("Steel Tee"); break;
                case 4 when Steel(): Profile("Steel Angle"); break;
                case 5 when Steel(): Profile("Steel Double Angle", "DIS"); break;
                case 6 when Steel(): Profile("Steel Tube"); break;
                case 11 when Steel(): Profile("Steel Double Channel", "DIS"); break;
                case 7 when Steel(): Say([Q("Steel Pipe"), "D", N(D(f, 12)), "T", N(D(f, 15))]); break;
                case 50 when Steel(): Say([Q("Steel Plate"), .. size]); break;
                case 51 when Steel(): Say([Q("Steel Rod"), "D", N(D(f, 12))]); break;
                case 41 when !Steel(): Profile("Concrete Box"); break;
                case 42 when !Steel(): Say([Q("Concrete Pipe"), "D", N(D(f, 12)), "T", N(D(f, 15))]); break;
                case 43 when !Steel(): Profile("Concrete Cross"); break;
                // A rectangle or circle of steel has the concrete name in ETABS's text too, and no bars (Y51, SWEEP4).
                case 8 or 9 when MaterialType(I(f, 6)) != 2:
                    all.Add(new("FRAMESECTION", name, "SHAPE", Set: [("SHAPE", Q(shape == 8 ? "Concrete Rectangular" : "Concrete Circle"))]));
                    all.Add(new("CONCRETESECTION", name, Instead: []));
                    break;
            }
        }

        /// <summary>The steel inside is named by its outline among the section's polygons, whose ninth field is the section's place in the list.</summary>
        void Embedded(Value f, string name, List<TextChange> all)
        {
            if (f.Field("Polygons")?.Items?.Select(x => x.Items is { Count: > 8 } ? I(x, 8) : 0).FirstOrDefault(x => x > 0) is > 0 and var inside)
                all.Add(new("FRAMESECTION", name, After: [TextLine(["FRAMESECTION", Q(name), "EMBEDDEDSECTION", Q(Name(frameSections, inside))])]));
        }

        /// <summary>A link of any type but Linear in ETABS's own lines (GP3 to GP5, 2026-12-31): one line per direction with its effective stiffness and damping and, when nonlinear, its own values.</summary>
        void LinkText(Value l, List<TextChange> all)
        {
            var (name, type) = (l.Field("Name")!.Text!, (int)I(l, 3));
            if (List(l, 16) is { Count: > 3 } pd && pd.Take(4).Any(x => x.Double != 0))
                all.Add(new("LINKPROP", name, "TYPE", Set: [.. new[] { "PDM2I", "PDM2J", "PDM3I", "PDM3J" }.Select((w, i) => (w, N(pd[i].Double)))]));
            // Its own mass, rotational masses and weight stand on the line of its type (SHOOK, SRUB, SDMP).
            (string, string?)[] own = [.. new[] { ("MASS", D(l, 4)), ("RMASS1", At(l, 5, 0)), ("RMASS2", At(l, 5, 1)), ("RMASS3", At(l, 5, 2)), ("WEIGHT", D(l, 6)) }.Where(x => x.Item2 != 0).Select(x => (x.Item1, (string?)N(x.Item2)))];
            if (own.Length > 0) all.Add(new("LINKPROP", name, "TYPE", Set: own));
            if (type is < 2 or > 9) return;
            var (ke, ce, k, p, active, nonlinear) = (List(l, 9), List(l, 10), List(l, 11), List(l, 15), List(l, 17), List(l, 18));
            if (ke.Count < 6 || ce.Count < 6 || k.Count < 6 || p.Count < 16 || active.Count < 6 || nonlinear.Count < 6) return;
            var lines = new List<string>();
            for (var d = 0; d < 6; d++)
            {
                if (List(l, 12) is { Count: > 5 } fixedDofs && fixedDofs[d].Number != 0) { lines.Add(TextLine(["LINKPROP", Q(name), "DOF", Q(Dofs[d]), "FIXED", Q("Yes")])); continue; }
                if (active[d].Number == 0) continue;
                List<string> w = ["DOF", Q(Dofs[d])];
                void Given(string word, double v) { if (v != 0) w.AddRange([word, N(v)]); }
                Given("KE", ke[d].Double);
                Given("CE", ce[d].Double);
                if (d is 1 or 2) Given("DJ", D(l, 6 + d)); // the distance of its shear from the end J
                if (nonlinear[d].Number != 0)
                {
                    w.AddRange(["NONLIN", Q("Yes")]);
                    if (type is not (8 or 9)) Given("K", k[d].Double);
                    // The values of a damper, gap, hook or Wen link stand six by six; an isolator's are of its two shears.
                    if (type is 2 or 3 or 4 or 5)
                        foreach (var (word, v) in (type switch { 2 => new[] { "C", "EXP" }, 5 => ["YIELD", "KRATIO", "EXP"], _ => ["OPEN"] }).Select((x, i) => (x, i)))
                            if (v * 6 + d < p.Count) w.AddRange([word, N(p[v * 6 + d].Double)]);
                    if (type == 2 && p[12].Double == 2) w.AddRange(["FIXEDLENGTHDAMPER", Q("Yes"), "FLDLENGTH", N(p[13].Double), "EXTENDERMODULUS", N(p[14].Double), "EXTENDERAREA", N(p[15].Double)]);
                    if (type is 6 or 7 && d is 1 or 2)
                        foreach (var (word, v) in (type == 6 ? new[] { "YIELD", "KRATIO" } : ["CSLOW", "CFAST", "RATE", "RADIUS"]).Select((x, i) => (x, i)))
                            if (v * 2 + d - 1 < p.Count) w.AddRange([word, N(p[v * 2 + d - 1].Double)]);
                    if (type == 7 && d == 0 && p.Count > EdbEdits.FrictionDamping) Given("CDAMP", p[EdbEdits.FrictionDamping].Double);
                    if (type == 9 && List(l, 19) is { Count: > 5 } h && h[d].Number is 1 or 2) w.AddRange(["HYSTYPE", Q(List(l, 19)[d].Number == 1 ? "Kinematic" : "Takeda")]);
                }
                var line = TextLine(["LINKPROP", Q(name), .. w]);
                lines.Add(line);
                // A multilinear direction's points follow its line, and then ETABS says the line again.
                if (type is 8 or 9 && nonlinear[d].Number != 0 && List(l, 29).Where(x => x.Items is { Count: > 3 } && x.Items[1].Number == d + 1).ToList() is { Count: > 0 } points)
                {
                    foreach (var pt in points) lines.Add($"  LINKPROPFORCEDISPL  {Q(name)}  DISPL {N(pt.Items![3].Double)} FORCE {N(pt.Items[2].Double)}");
                    lines.Add($"  LINKPROP  {Q(name)} {line}");
                }
            }
            all.Add(new("LINKPROP", name, "!TYPE", Instead: lines));
        }

        static double At(Value v, int at, int i) => List(v, at) is { } all && i < all.Count ? all[i].Double : 0;

        void CaseText(Value c, List<TextChange> all)
        {
            var name = c.Field("Name")!.Text!;
            var type = c.Field("Type")!.Number;
            // A Ritz case's target participation, which ETABS writes when it is not 99.
            if (type == 7)
                foreach (var l in Records(c, 18).Where(l => l.Class == "LoadAssignment" && l.Field("TargetMassRatio")!.Double is not (0 or 99)))
                    all.Add(new("LOADCASE", name, I(l, 1) == 2 ? "ACCEL" : "LOADPAT", I(l, 1) == 2 ? Word(["", "UX", "UY", "UZ"], I(l, 2)) : Name(patterns, I(l, 2)), [("TARGETPAR", N(l.Field("TargetMassRatio")!.Double))]));
            if (type is not (11 or 12)) return;
            var after = new List<string>();
            if (type == 12) all.Add(new("LOADCASE", name, "TYPE", Set: [("MASSSOURCE", Q(MassSourceName(Text(c.Field("MassSourceGuid"))) ?? "Previous"))]));
            var i = c.Items!;
            if (i.Count > 34 && i[34] is { Items.Count: > 2 } damping)
                if (D(damping, 2) == 1) after.Add(TextLine(["LOADCASE", Q(name), "PRODAMPTYPE", Q("Direct"), .. D(damping, 0) != 0 ? ["MASSCOEFF", N(D(damping, 0))] : Array.Empty<string>(), .. D(damping, 1) != 0 ? ["STIFFCOEFF", N(D(damping, 1))] : Array.Empty<string>()]));
                else all.Add(new("", $"load case {name}: its damping by periods or frequencies"));
            // Newmark by its two numbers; ETABS says nothing of Hilber-Hughes-Taylor with an alpha of 0, its own default (E-LDH).
            if (i.FirstOrDefault(v => v.Class == "TimeIntegration") is { Items.Count: > 7 } time)
                if (I(time, 0) == 1) after.Add(TextLine(["LOADCASE", Q(name), "TIMEINTTYPE", Q("Newmark"), "GAMMA", N(D(time, 1)), "BETA", N(D(time, 2))]));
                else if (I(time, 0) != 4 || D(time, 7) != 0) all.Add(new("", $"load case {name}: its time integration"));
            if (type == 12 && i.FirstOrDefault(v => v.Class == "SolutionControl") is { Items.Count: > 50 } nl && I(nl, 48) == 1)
                after.Add(TextLine(["LOADCASE", Q(name), "SOLUTIONSCHEME", Q("Iterative Events"), "MAXEVENTSPERSTEP", N(I(nl, 47)), .. I(nl, 45) == 0 && I(nl, 49) == 0 ? ["USELINESEARCH", Q("No")] : Array.Empty<string>()]));
            if (after.Count > 0) all.Add(new("LOADCASE", name, After: after));
        }
    }
}
