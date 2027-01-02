using System.Globalization;
using CsiProMax.E2k;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>
/// Post-tensioning and slab design input as ETABS and SAFE keep it: tendon sections, tendons (plan layout, vertical
/// profile, strands, bonding), their jacking loads and losses, the hyperstatic load case, and design strips with their
/// strip design overwrites. Kept in the model's own e2k sections, word for word as ETABS 20 writes them (read from
/// ETABS's own export of its "ACI 318-19 PT-SL Ex001" example, tests/CsiProMax.Tests/samples/etabs-PT-SL-v20.e2k), so a
/// file from ETABS keeps everything it had and what the Modeler adds is what ETABS writes itself. The .f2k and .s2k
/// writers read the same objects through <see cref="Tendons"/> and <see cref="Strips"/>.
/// </summary>
public static class SlabDefs
{
    public const string TendonSections = "TENDON SECTIONS";
    public const string TendonConnect = "TENDON CONNECTIVITIES";
    public const string TendonLayout = "TENDON HORIZONTAL LAYOUT";
    public const string TendonProfile = "TENDON VERTICAL PROFILE";
    public const string StripGeometry = "STRIP GEOMETRY";
    public const string TendonAssigns = "TENDON ASSIGNS";
    public const string TendonLoads = "TENDON OBJECT LOADS";
    public const string SlabPreferences = "CONCRETE SLAB DESIGN PREFERENCES";
    public const string StripOverwrites = "CONCRETE SLAB DESIGN OVERWRITES - STRIP BASED";
    public const string FemOverwrites = "CONCRETE SLAB DESIGN OVERWRITES - FEM BASED";
    public const string PunchingOverwrites = "CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL";
    public const string PunchingPerimeter = "CONCRETE SLAB DESIGN PUNCHING OVERWRITES - USER PERIMETER";
    public const string PunchingOpenings = "CONCRETE SLAB DESIGN PUNCHING OVERWRITES - USER OPENINGS";

    /// <summary>ETABS 20's own order of the sections around these (from its export), so a new section goes where ETABS puts it.</summary>
    public static readonly string[] FileOrder =
    [
        "PROGRAM INFORMATION", "CONTROLS", "STORIES - IN SEQUENCE FROM TOP", "GRIDS", "DIAPHRAGM NAMES", "MATERIAL PROPERTIES", "REBAR DEFINITIONS",
        "FRAME SECTIONS", "AUTO SELECT SECTION LISTS", "CONCRETE SECTIONS", TendonSections, "SLAB PROPERTIES", "DECK PROPERTIES", "WALL PROPERTIES",
        "LINK PROPERTIES", "PANEL ZONE PROPERTIES", "PIER/SPANDREL NAMES", "POINT COORDINATES", "LINE CONNECTIVITIES", "AREA CONNECTIVITIES",
        TendonConnect, TendonLayout, TendonSupports, TendonProfile, StripGeometry, "GROUPS", "POINT ASSIGNS", "LINE ASSIGNS", "AREA ASSIGNS", TendonAssigns,
        "LOAD PATTERNS", "POINT OBJECT LOADS", "FRAME OBJECT LOADS", "SHELL OBJECT LOADS", TendonLoads, "ANALYSIS OPTIONS", "MASS SOURCE",
        "FUNCTIONS", "GENERALIZED DISPLACEMENTS", "LOAD CASES", "LOAD COMBINATIONS", "GENERAL DESIGN PREFERENCES", "STEEL DESIGN PREFERENCES",
        "CONCRETE DESIGN PREFERENCES", "COMPOSITE DESIGN PREFERENCES", "COMPOSITE COLUMN DESIGN PREFERENCES", "WALL DESIGN PREFERENCES",
        SlabPreferences, StripOverwrites, FemOverwrites, PunchingOverwrites, PunchingPerimeter,
    ];

    /// <summary>Where the jack is, as the tools name it, and as ETABS's .e2k and SAFE's .f2k write it. "End" and "J End" are
    /// from ETABS 20 and SAFE 20, "Both" from ETABS 23.2; the rest follow the same pattern and are checked by the field test.</summary>
    public static readonly (string Key, string E2k, string F2k)[] JackEnds = [("I", "Start", "I End"), ("J", "End", "J End"), ("Both", "Both", "Both Ends")];

    public static readonly string[] StripDesignTypes = ["Column", "Middle", "No Design"];

    // ---- the model's own sections ----

    private static RawSection? Find(StructuralModel m, string heading) => m.Passthrough.Find(s => s.Heading == heading);

    /// <summary>The section, made where ETABS puts it when the model has none yet.</summary>
    public static RawSection Section(StructuralModel m, string heading)
    {
        var s = Find(m, heading);
        if (s is not null) return s;
        var at = Array.IndexOf(FileOrder, heading);
        var after = "";
        for (var i = at - 1; i >= 0; i--)
        {
            var h = FileOrder[i];
            if (Find(m, h) is not null || E2kSections.IsKnown(h)) { after = h; break; }
        }
        s = new RawSection { Heading = heading, After = after };
        m.Passthrough.Add(s);
        return s;
    }

    private static IEnumerable<List<string>> Rows(StructuralModel m, string heading, string word) =>
        (Find(m, heading)?.Lines ?? []).Select(Tokenize).Where(t => t.Count > 1 && t[0] == word);

    private static void RemoveRows(StructuralModel m, string heading, Func<List<string>, bool> which)
    {
        var s = Find(m, heading);
        if (s is null) return;
        s.Lines.RemoveAll(l => Tokenize(l) is { Count: > 1 } t && which(t));
        if (s.Lines.Count == 0) m.Passthrough.Remove(s);
    }

    private static bool Is(List<string> t, string name, string? story) =>
        Unquote(t[1]) == name && (story is null || t.Count > 2 && string.Equals(Unquote(t[2]), story, StringComparison.OrdinalIgnoreCase));

    private static double D(IReadOnlyList<string> t, string key, double fallback = 0) => TryNumber(Value(t, key), out var d) ? d : fallback;

    private static string N(double v) => Number(Math.Round(v, 9));

    // ---- tendon sections ----

    public sealed record TendonSection(string Name, string Material, double StrandArea, string Notes = "");

    /// <summary>SAP2000's own table of tendon sections (Define > Section Properties > Tendon Sections), where a SAP2000
    /// model read from its .SDB or .s2k keeps the ones the file has.</summary>
    public const string SapTendonTable = "Tendon Section Definitions";

    /// <summary>Every tendon section of the model: the Engine's own and, in a SAP2000 model, the ones SAP2000's table
    /// holds. A section the Engine made and saved into the .SDB comes back in that table when the model is read again, so
    /// the next step that named it said "There is no tendon section 'CPM-T15'" (SAP2000 every-command test on P01 and
    /// Model-B, 2026-12-14: define_tendon_section, save, then draw_tendon or a delete of it).</summary>
    public static List<TendonSection> TendonSectionList(StructuralModel m)
    {
        var own = OwnTendonSections(m);
        // Tendon1 of no material is the blank ETABS model's, not SAP2000's (S4a's own list is TEN1 alone; form check 2026-12-23).
        if (m.Target == ProgramOptions.Sap2000) own.RemoveAll(t => t.Material.Trim().Length == 0);
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(SapTendonTable) ?? [])
            if (r.GetValueOrDefault("TendonSect") is { Length: > 0 } name && !own.Exists(t => t.Name == name))
                own.Add(new TendonSection(name, r.GetValueOrDefault("Material") ?? "", double.TryParse(r.GetValueOrDefault("Area"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a) ? a : 0));
        return own;
    }

    /// <summary>The tendon sections the Engine itself holds (its TENDON SECTIONS lines), which the .s2k writer writes;
    /// SAP2000's own rows go back as the file had them.</summary>
    public static List<TendonSection> OwnTendonSections(StructuralModel m) =>
        Rows(m, TendonSections, "TENDONSECTION").Select(t => new TendonSection(Unquote(t[1]), Value(t, "MATERIAL") ?? "", D(t, "STRANDAREA"), Value(t, "NOTES") ?? "")).ToList();

    /// <summary>Takes a tendon section's row out of SAP2000's own table (it is redefined by the Engine, or deleted).</summary>
    private static void RemoveSapTendonRow(StructuralModel m, string name)
    {
        if (m.DefinitionTables?.GetValueOrDefault(SapTendonTable) is not { } rows) return;
        rows.RemoveAll(r => r.GetValueOrDefault("TendonSect") == name);
        if (rows.Count == 0) m.DefinitionTables!.Remove(SapTendonTable);
    }

    /// <summary>Adds or changes a tendon section. notes: null keeps the ones it has. was: the name it had, when the form gives it
    /// another one; it keeps its place in the list and the tendons that use it follow its name.</summary>
    public static TendonSection SetTendonSection(StructuralModel m, string name, string material, double strandArea, string? notes = null, string? was = null)
    {
        Named(name, "tendon section");
        var mat = m.Materials.Find(x => x.Name == material) ?? throw new ArgumentException($"There is no material '{material}'. Define a Tendon material first (Define > Material Properties).");
        if (!mat.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"'{material}' is a {mat.Type} material; a tendon section takes a Tendon material.");
        if (!(strandArea > 0) || !double.IsFinite(strandArea)) throw new ArgumentException("The strand area is more than 0.");
        if (notes?.Contains('"') == true) throw new ArgumentException("The notes cannot have a double quote in them.");
        var old = was is { Length: > 0 } ? was : name;
        if (old != name)
        {
            if (!OwnTendonSections(m).Exists(s => s.Name == old)) throw new ArgumentException($"There is no tendon section '{old}'.");
            if (TendonSectionList(m).Exists(s => s.Name == name)) throw new ArgumentException($"There is already a tendon section '{name}'.");
        }
        notes = (notes ?? OwnTendonSections(m).Find(s => s.Name == old)?.Notes ?? "").ReplaceLineEndings(" ").Trim();
        var at = Find(m, TendonSections)?.Lines.FindIndex(l => Tokenize(l) is { Count: > 1 } t && t[0] == "TENDONSECTION" && Unquote(t[1]) == old) ?? -1;
        RemoveRows(m, TendonSections, t => t[0] == "TENDONSECTION" && Unquote(t[1]) == old);
        RemoveSapTendonRow(m, old);
        var lines = Section(m, TendonSections).Lines;
        lines.Insert(at >= 0 && at <= lines.Count ? at : lines.Count, Line([.. new[] { "TENDONSECTION", Quote(name), "MATERIAL", Quote(material), "STRANDAREA", E2kText.Number(strandArea) }, .. notes.Length > 0 ? new[] { "NOTES", Quote(notes) } : []]));
        if (old != name && Find(m, TendonAssigns) is { } assigns)
            for (var i = 0; i < assigns.Lines.Count; i++)
                if (Tokenize(assigns.Lines[i]) is { Count: > 2 } t && t[0] == "TENDONASSIGN" && t.IndexOf("PROPERTY") is > 0 and var p && p + 1 < t.Count && Unquote(t[p + 1]) == old) { t[p + 1] = Quote(name); assigns.Lines[i] = Line(t); }
        return new TendonSection(name, material, strandArea, notes);
    }

    /// <summary>Takes out every tendon section the Engine holds, before a file's own list is read in its place.</summary>
    internal static void ClearTendonSections(StructuralModel m) => RemoveRows(m, TendonSections, t => t[0] == "TENDONSECTION");

    /// <summary>A file's tendon section with no material (a blank model's Tendon1), kept as the file has it.</summary>
    public static void KeepTendonSection(StructuralModel m, string name, double strandArea, string notes)
    {
        Named(name, "tendon section");
        RemoveRows(m, TendonSections, t => t[0] == "TENDONSECTION" && Unquote(t[1]) == name);
        Section(m, TendonSections).Lines.Add(Line([.. new[] { "TENDONSECTION", Quote(name), "MATERIAL", Quote(" "), "STRANDAREA", E2kText.Number(strandArea) }, .. notes.Length > 0 ? new[] { "NOTES", Quote(notes) } : []]));
    }

    public static void DeleteTendonSection(StructuralModel m, string name)
    {
        if (!TendonSectionList(m).Exists(s => s.Name == name)) throw new ArgumentException($"There is no tendon section '{name}'.");
        var user = Tendons(m).FirstOrDefault(t => t.Section == name);
        if (user is not null) throw new ArgumentException($"The tendon section '{name}' is used by tendon {user.Name}; change that first.");
        // A SAP2000 tendon (its own Tendon Section Assignments row) that uses it, the same way.
        var (assigned, field, _, _) = SapOtherObjects.Property("tendon");
        if (SapOtherObjects.Kept(m, assigned).FirstOrDefault(r => r.GetValueOrDefault(field) == name) is { } sapUser)
            throw new ArgumentException($"The tendon section '{name}' is used by tendon {sapUser.GetValueOrDefault("Tendon")}; change that first.");
        RemoveRows(m, TendonSections, t => t[0] == "TENDONSECTION" && Unquote(t[1]) == name);
        RemoveSapTendonRow(m, name);
    }

    // ---- tendons ----

    /// <summary>One span of a tendon's vertical profile, of one of ETABS's eleven types (<see cref="SpanTypes"/>); D and ZD are the second point of a span
    /// harped at two points (D from the left end too): its length, the inflection points A and B and the low point C as fractions of the length, and
    /// the height of the tendon's centroid at the left end, the low point and the right end (ZL, ZC, ZR, elevations).</summary>
    public sealed record TendonSpan(double Length, double A, double B, double C, double ZL, double ZC, double ZR, string Label = "", string Type = "Reverse Parabola", double D = 0.7, double? ZD = null);

    public sealed record TendonJack(string TransferPattern, string FinalPattern, double Stress, string End);

    /// <summary>The losses (Assign > Tendon Loads > Tendon Losses): "Fixed" (stresses lost at stressing and in the long term),
    /// "Percent" (percentages of the jacking stress), or "Detailed": friction (curvature and wobble coefficients), anchorage
    /// set slip, and the long-term stresses lost to elastic shortening, creep, shrinkage and steel relaxation. As ETABS 23.2
    /// writes them (its export of PT-SL Ex001 with both, 2026-11-26).</summary>
    public sealed record TendonLoss(string Method, double Stressing, double LongTerm, double Curvature = 0, double Wobble = 0, double AnchorSlip = 0,
        double ElasticShortening = 0, double Creep = 0, double Shrinkage = 0, double Relaxation = 0);

    public static readonly string[] LossMethods = ["Fixed", "Percent", "Detailed"];

    private static TendonLoss ReadLoss(IReadOnlyList<string> l) => (Value(l, "LOSSTYPE") ?? "Fixed").ToUpperInvariant() switch
    {
        "PERCENT" => new TendonLoss("Percent", D(l, "LOSSPERCENTST"), D(l, "LOSSPERCENTLT")),
        "DETAILED" => new TendonLoss("Detailed", 0, 0, D(l, "CURVCOEFF"), D(l, "WOBBLECOEFF"), D(l, "ANCHORSLIP"), D(l, "ELASTICSHORT"), D(l, "CREEPSTRESS"), D(l, "SHRINKSTRESS"), D(l, "STEELRELAX")),
        _ => new TendonLoss("Fixed", D(l, "LOSSFIXEDST"), D(l, "LOSSFIXEDLT")),
    };

    private static List<string> LossLine(string name, string story, TendonLoss loss)
    {
        List<string> t = ["TENDONLOAD", Quote(name), Quote(story), "TYPE", Quote("Losses"), "LOSSTYPE", Quote(loss.Method)];
        if (loss.Method == "Percent") t.AddRange(["LOSSPERCENTST", N(loss.Stressing), "LOSSPERCENTLT", N(loss.LongTerm)]);
        else if (loss.Method == "Detailed")
            t.AddRange(["CURVCOEFF", N(loss.Curvature), "WOBBLECOEFF", N(loss.Wobble), "ANCHORSLIP", N(loss.AnchorSlip), "ELASTICSHORT", N(loss.ElasticShortening),
                "CREEPSTRESS", N(loss.Creep), "SHRINKSTRESS", N(loss.Shrinkage), "STEELRELAX", N(loss.Relaxation)]);
        else t.AddRange(["LOSSFIXEDST", N(loss.Stressing), "LOSSFIXEDLT", N(loss.LongTerm)]);
        return t;
    }

    /// <summary>A short description of the losses, for answers.</summary>
    public static string Describe(TendonLoss l) => l.Method switch
    {
        "Percent" => $"{l.Stressing}% at stressing, {l.LongTerm}% long term",
        "Detailed" => $"friction {l.Curvature}/{l.Wobble}, anchor set {l.AnchorSlip}; long term: shortening {l.ElasticShortening}, creep {l.Creep}, shrinkage {l.Shrinkage}, relaxation {l.Relaxation}",
        _ => $"{l.Stressing} at stressing, {l.LongTerm} long term",
    };

    /// <summary>SAFE's Tendon Layer list, in its order (Ehab's tendon-layer-b.FDB, 2026-12-23).</summary>
    public static readonly string[] TendonLayers = ["Other", "A", "B"];

    public sealed record Tendon(string Name, string Story, List<string> Points, List<double[]> Plan, double Datum,
        List<TendonSpan> Spans, string Section, int Strands, bool Bonded, TendonJack? Jack, TendonLoss? Loss)
    {
        /// <summary>The tendon's layer, SAFE's Tendon Layer list: Other, A or B.</summary>
        public string Layer { get; init; } = "Other";

        /// <summary>The form's Minimum Radius, in the model's length; null when its line does not say.</summary>
        public double? MinRadius { get; init; }

        /// <summary>The plan length of the tendon.</summary>
        public double Length => Enumerable.Range(1, Math.Max(0, Plan.Count - 1)).Sum(i => Math.Sqrt(Math.Pow(Plan[i][0] - Plan[i - 1][0], 2) + Math.Pow(Plan[i][1] - Plan[i - 1][1], 2)));

        /// <summary>The tendon's height at a distance along its plan.</summary>
        public double ZAt(double s)
        {
            var start = 0.0;
            foreach (var sp in Spans)
            {
                if (s <= start + sp.Length + 1e-9 || ReferenceEquals(sp, Spans[^1])) return SpanZ(sp, Math.Clamp(s - start, 0, sp.Length));
                start += sp.Length;
            }
            return Datum;
        }

        /// <summary>Points along the tendon in 3D, for drawing: (x, y, z) every so often.</summary>
        public List<double[]> Shape(int perSpan = 16)
        {
            var list = new List<double[]>();
            var total = Length;
            if (total <= 0) return list;
            var n = Math.Max(2, perSpan * Math.Max(1, Spans.Count));
            var places = Enumerable.Range(0, n + 1).Select(k => total * k / n).ToList();
            // A harped or straight span turns at its own points, which an even step passes by.
            var from = 0.0;
            foreach (var sp in Spans)
            {
                if (sp.Type is not ("Parabola" or "Reverse Parabola"))
                    places.AddRange(new[] { sp.A, sp.C, sp.Type == "Harped Two Points" ? sp.D : sp.C, 1 - sp.B }.Where(f => f is > 0 and < 1).Select(f => from + f * sp.Length));
                from += sp.Length;
            }
            foreach (var s in places.Where(s => s <= total).Distinct().Order())
            {
                var (x, y) = PlanAt(s);
                list.Add([x, y, ZAt(s)]);
            }
            return list;
        }

        public (double X, double Y) PlanAt(double s)
        {
            for (var i = 1; i < Plan.Count; i++)
            {
                var len = Math.Sqrt(Math.Pow(Plan[i][0] - Plan[i - 1][0], 2) + Math.Pow(Plan[i][1] - Plan[i - 1][1], 2));
                if (s <= len || i == Plan.Count - 1)
                {
                    var f = len <= 0 ? 0 : Math.Clamp(s / len, 0, 1);
                    return (Plan[i - 1][0] + f * (Plan[i][0] - Plan[i - 1][0]), Plan[i - 1][1] + f * (Plan[i][1] - Plan[i - 1][1]));
                }
                s -= len;
            }
            return (Plan[0][0], Plan[0][1]);
        }
    }

    /// <summary>The height of a span at x from its left end, as ETABS 23.2 draws each of its eleven profiles (its own drawing points of one tendon saved
    /// with each, 2026-12-31): level over A and B but for the reversed ones. A reverse parabola curves the other way over them.</summary>
    public static double SpanZ(TendonSpan sp, double x)
    {
        var L = sp.Length;
        if (L <= 0) return sp.ZL;
        static double Line(double x, double x0, double z0, double x1, double z1) => x1 - x0 <= 1e-12 ? z1 : z0 + (z1 - z0) * (x - x0) / (x1 - x0);
        static double Sq(double v) => v * v;
        double a = Math.Clamp(sp.A, 0, 1) * L, b = Math.Clamp(sp.B, 0, 1) * L, e = L - b, xc = sp.C * L, zl = sp.ZL, zr = sp.ZR;
        switch (sp.Type)
        {
            case "Linear": return x <= a ? zl : x >= e ? zr : Line(x, a, zl, e, zr);
            case "Partial Harp - Left": return x >= e ? zr : Line(x, 0, zl, e, zr);
            case "Partial Harp - Right": return x <= a ? zl : Line(x, a, zl, L, zr);
            case "Partial Parabola - Left": return x >= e ? zr : zl + (zr - zl) * Sq(x / e);
            case "Partial Parabola - Right": return x <= a ? zl : zr + (zl - zr) * Sq((L - x) / (L - a));
            case "Partial Reverse Parabola - Left": return x <= e ? zl + (zr - zl) * x * x / (L * (L - Math.Min(b, L * 0.999999))) : zr - (zr - zl) * Sq(L - x) / (L * b);
            case "Partial Reverse Parabola - Right":
            {
                // ETABS's own points, which have a step at A: they are not the mirror of the left one's.
                double f = a / L, n = Sq(1 - f) + f * f;
                return x <= a ? zl - (zl - zr) * Sq(x / L) * f * f / n : zr + (zl - zr) * Sq((L - x) / L) / n;
            }
            case "Harped One Point": return x <= a ? zl : x >= e ? zr : x <= xc ? Line(x, a, zl, xc, sp.ZC) : Line(x, xc, sp.ZC, e, zr);
            case "Harped Two Points":
            {
                double xd = sp.D * L, zd = sp.ZD ?? MiddleD(sp.ZC, zr);
                return x <= a ? zl : x >= e ? zr : x <= xc ? Line(x, a, zl, xc, sp.ZC) : x <= xd ? Line(x, xc, sp.ZC, xd, zd) : Line(x, xd, zd, e, zr);
            }
            case "Parabola": return x <= a ? zl : x >= e ? zr : x <= xc ? sp.ZC + (zl - sp.ZC) * Sq((xc - x) / (xc - a)) : sp.ZC + (zr - sp.ZC) * Sq((x - xc) / (e - xc));
        }
        return x <= xc ? Half(x, xc, zl, sp.ZC, Math.Min(a, xc)) : Half(L - x, L - xc, zr, sp.ZC, Math.Min(b, L - xc));
    }

    /// <summary>The minimum radius ETABS 23.2 gives a tendon drawn in it: 1 m, and 36 in in a U.S. model (its saves of each).</summary>
    public static double DefaultMinRadius(Units units)
    {
        var us = units.Force.Equals("LB", StringComparison.OrdinalIgnoreCase) || units.Force.Equals("KIP", StringComparison.OrdinalIgnoreCase);
        return Math.Round((us ? 0.9144 : 1) / (ModelUnits.LengthM(units.Length) ?? 1), 9);
    }

    /// <summary>The height ETABS gives the second point of a span that has none of its own: half way from the low point to the right end (its Quick Tendon Layout, 2026-12-31).</summary>
    internal static double MiddleD(double zc, double zr) => (zc + zr) / 2;

    /// <summary>The places ETABS 23.2 draws a span at, from its left end. Its own A, C, D and B and the plan points of the tendon in it (<paramref name="plan"/>, from the
    /// span's left end) part it, and each part has equal steps of 24 in (0.6096 m, <paramref name="inches24"/> in the model's length), a tenth of a step over being let
    /// go: 1.3 m has three, 0.65 m one. Every tendon of LAYOUT, 2 to 38 m long with one to five spans, has its points there (2026-12-31).</summary>
    public static List<double> SpanSteps(TendonSpan sp, double inches24, IEnumerable<double>? plan = null)
    {
        var stops = new List<double> { 0 };
        foreach (var v in new[] { sp.A, sp.C, sp.D, 1 - sp.B, 1 }.Concat((plan ?? []).Select(p => p / sp.Length)).Where(v => v is > 0 and <= 1).Order())
            if (v - stops[^1] > 1e-7) stops.Add(v);
        var steps = new List<double> { 0 };
        for (var i = 1; i < stops.Count; i++)
        {
            double from = stops[i - 1], part = stops[i] - from;
            var n = Math.Max(1, (int)Math.Ceiling(part * sp.Length / inches24 - 0.1));
            for (var k = 1; k <= n; k++) steps.Add(k == n ? stops[i] * sp.Length : (from + part * k / n) * sp.Length);
        }
        return steps;
    }

    /// <summary>From the high end (u = 0, height zh) to the low point (u = w, height zl), with a reversed parabola over the
    /// first r: two parabolas meeting with the same slope at u = r.</summary>
    private static double Half(double u, double w, double zh, double zl, double r)
    {
        if (w <= 0) return zl;
        var drop = zh - zl;
        if (r <= 1e-12) { var f = (w - u) / w; return zl + drop * f * f; }
        // Main parabola z = zl + k (w - u)^2 from r to w; the reversed one z = zh - j u^2 from 0 to r; same height and slope at r.
        var k = drop / (w * (w - r));
        var j = k * (w - r) / r;
        return u <= r ? zh - j * u * u : zl + k * (w - u) * (w - u);
    }

    public const string TendonSupports = "TENDON SUPPORT POINTS";

    /// <summary>
    /// Whether ETABS of this version writes a tendon's support points and its profile heights from the tendon's datum.
    /// ETABS 23.2 does ("$ TENDON SUPPORT POINTS", ZL -5 ZC -9 ZR -5 in its export of PT-SL Ex001); ETABS 20 does neither
    /// (ZL 43 ZC 39 ZR 43, the heights themselves). ETABS 23 drops the WHOLE .e2k, with no message, when a tendon has no
    /// support points (bisected on Ahmed's PC, main 3cdc64d run, 2026-11-26: 4 stories, 0 frames, 0 areas).
    /// </summary>
    public static bool WritesSupportPoints(string? version) =>
        int.TryParse((version ?? "").Split('.')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major) && major >= 23;

    /// <summary>
    /// The kept sections as ETABS of the model's version reads them: from ETABS 23 on, the tendons' support points
    /// (one at each end of each span, with its distance along the tendon as a fraction and its height) and the profile
    /// heights from the datum. The model keeps ETABS 20's form (heights themselves, no support points).
    /// </summary>
    public static List<RawSection> ForEtabs(StructuralModel m, List<RawSection> sections)
    {
        if (!WritesSupportPoints(m.ProgramVersion)) return sections.Where(r => r.Heading != TendonSupports).ToList();
        var tendons = Tendons(m);
        if (tendons.Count == 0) return sections.Where(r => r.Heading != TendonSupports).ToList();
        var datum = tendons.ToDictionary(t => (t.Name, t.Story.ToUpperInvariant()), t => t.Datum);
        var list = new List<RawSection>();
        foreach (var r in sections)
        {
            if (r.Heading == TendonSupports) continue;
            if (r.Heading != TendonProfile) { list.Add(r); continue; }
            var lines = r.Lines.Select(l =>
            {
                var t = Tokenize(l);
                if (t.Count < 3 || t[0] != "TENDONVP" || !datum.TryGetValue((Unquote(t[1]), Unquote(t[2]).ToUpperInvariant()), out var d)) return l;
                for (var i = 3; i + 1 < t.Count; i++)
                    if (t[i] is "ZL" or "ZC" or "ZD" or "ZR" && TryNumber(t[i + 1], out var z)) t[i + 1] = N(z - d);
                return Line(t);
            }).ToList();
            list.Add(new RawSection { Heading = r.Heading, After = TendonSupports, Lines = lines });
        }
        var sp = new List<string>();
        foreach (var t in tendons)
        {
            var q = Quote(t.Name); var st = Quote(t.Story);
            // What each support is (a column, a beam, a wall, the user's own point) is the program's own finding, so the points read
            // go back as they were while they still stand on this tendon (ETABS 24.0.0's texts in Yousef's Cobalt, 2026-12-31: all came out "None").
            if (AsRead(t) is { } read) { sp.AddRange(read); continue; }
            if (t.Spans.Count == 0 || t.Length <= 0) continue;
            sp.Add(Line(["TENDONSP", q, st, "NUMSUPPORTS", (t.Spans.Count + 1).ToString(CultureInfo.InvariantCulture)]));
            var at = 0.0;
            for (var k = 0; k <= t.Spans.Count; k++)
            {
                if (k > 0) at += t.Spans[k - 1].Length;
                var s = Math.Min(at, t.Length);
                var (x, y) = t.PlanAt(s);
                var z = k == 0 ? t.Spans[0].ZL : t.Spans[k - 1].ZR;
                sp.Add(Line(["TENDONSP", q, st, "SUPPNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "SUPPORTTYPE", Quote("None"), "RD", N(s / t.Length),
                    "GLOBALX", N(x), "GLOBALY", N(y), "GLOBALZ", N(z)]));
            }
        }
        if (sp.Count > 0) list.Add(new RawSection { Heading = TendonSupports, After = TendonLayout, Lines = sp });
        return list;

        List<string>? AsRead(Tendon t)
        {
            var kept = (m.TendonSupportPoints ?? []).Select(Tokenize).Where(r => r.Count > 2 && Is(r, t.Name, t.Story)).ToList();
            var points = kept.Where(r => r.Contains("SUPPNUM")).ToList();
            if (points.Count < 2 || t.Spans.Count > 0 && points.Count != t.Spans.Count + 1) return null;
            // A curved segment's own length is not worked out here, so only a straight tendon's points are set against its spans one by one; any
            // tendon's first point and the steps of its profile are. The heights may be off the datum by the tendon's own offset.
            var straight = Rows(m, TendonLayout, "TENDONHL").Where(h => Is(h, t.Name, t.Story)).All(h => Value(h, "CURVETYPE") is not { } c || Unquote(c) == "Straight");
            var (close, first) = (Math.Max(t.Length, 1e-9) * 0.01, 0.0);
            var at = 0.0;
            for (var k = 0; k < points.Count; k++)
            {
                if (Value(points[k], "GLOBALX") is not { } gx || Value(points[k], "GLOBALY") is not { } gy || Value(points[k], "GLOBALZ") is not { } gz
                    || !TryNumber(gx, out var x) || !TryNumber(gy, out var y) || !TryNumber(gz, out var z)) return null;
                if (t.Spans.Count == 0 || t.Length <= 0) continue;
                if (k > 0) at += t.Spans[k - 1].Length;
                var (px, py) = t.PlanAt(Math.Min(at, t.Length));
                var off = z - (k == 0 ? t.Spans[0].ZL : t.Spans[k - 1].ZR);
                if (k == 0) first = off;
                if ((straight || k == 0) && (Math.Abs(px - x) > close || Math.Abs(py - y) > close) || Math.Abs(off - first) > close * 0.01) return null;
            }
            if (!kept.Exists(r => r.Contains("NUMSUPPORTS"))) kept.Insert(0, ["TENDONSP", Quote(t.Name), Quote(t.Story), "NUMSUPPORTS", points.Count.ToString(CultureInfo.InvariantCulture)]);
            return kept.Select(r => Line(r)).ToList();
        }
    }

    /// <summary>
    /// A file in ETABS 23's form (with support points) back to the model's form: profile heights from the datum become
    /// heights, and the support points are kept aside (written back for a tendon still as it was, from the spans for another).
    /// </summary>
    public static void FromEtabs(StructuralModel m)
    {
        var sp = Find(m, TendonSupports);
        if (sp is null) return;
        m.Passthrough.Remove(sp);
        m.TendonSupportPoints = sp.Lines.Where(l => Tokenize(l) is { Count: > 2 } t && t[0] == "TENDONSP").ToList() is { Count: > 0 } read ? read : null;
        var vp = Find(m, TendonProfile);
        if (vp is null) return;
        var datum = new Dictionary<(string, string), double>();
        foreach (var h in Rows(m, TendonLayout, "TENDONHL").Where(h => h.Count > 2 && Value(h, "GLOBALZ") is not null))
            datum.TryAdd((Unquote(h[1]), Unquote(h[2]).ToUpperInvariant()), D(h, "GLOBALZ"));
        vp.Lines = vp.Lines.Select(l =>
        {
            var t = Tokenize(l);
            if (t.Count < 3 || t[0] != "TENDONVP" || !datum.TryGetValue((Unquote(t[1]), Unquote(t[2]).ToUpperInvariant()), out var d)) return l;
            for (var i = 3; i + 1 < t.Count; i++)
                if (t[i] is "ZL" or "ZC" or "ZD" or "ZR" && TryNumber(t[i + 1], out var z)) t[i + 1] = N(z + d);
            return Line(t);
        }).ToList();
    }

    /// <summary>Each story's elevation by its name, to give <see cref="TendonsFollowStories"/> once the stories are changed.</summary>
    public static Dictionary<string, double> StoryLevels(StructuralModel m) =>
        Enumerable.Range(0, m.Stories.Count).GroupBy(i => m.Stories[i].Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => m.Elevation(g.First()), StringComparer.OrdinalIgnoreCase);

    /// <summary>Raises or lowers each tendon whose story moved with it: its lines hold elevations, which stayed where they were
    /// when a story's height changed or one was put in below (2026-12-23). One already at its story's new level is left.</summary>
    public static void TendonsFollowStories(StructuralModel m, IReadOnlyDictionary<string, double> was)
    {
        foreach (var t in Tendons(m))
        {
            if (m.StoryIndex(t.Story) is var i && i < 0 || !was.TryGetValue(t.Story, out var from)) continue;
            var up = m.Elevation(i) - from;
            if (Math.Abs(up) < 1e-9 || Math.Abs(t.Datum - from) > 1e-6) continue;
            m.TendonSupportPoints = m.TendonSupportPoints?.Select(l =>
            {
                var w = Tokenize(l);
                if (w.Count > 3 && Is(w, t.Name, t.Story) && w.IndexOf("GLOBALZ") is > 0 and var z && z + 1 < w.Count && TryNumber(w[z + 1], out var height)) w[z + 1] = N(height + up);
                return Line(w);
            }).ToList();
            var relative = Find(m, TendonSupports) is not null; // ETABS 23's form: the profile is from the datum
            foreach (var (heading, word, keys) in new[] { (TendonLayout, "TENDONHL", new[] { "GLOBALZ" }), (TendonSupports, "TENDONSP", ["GLOBALZ"]), (TendonProfile, "TENDONVP", relative ? [] : ["ZL", "ZC", "ZD", "ZR"]) })
                if (Find(m, heading) is { } section)
                    section.Lines = section.Lines.Select(l =>
                    {
                        var w = Tokenize(l);
                        if (w.Count < 3 || w[0] != word || !Is(w, t.Name, t.Story)) return l;
                        for (var k = 3; k + 1 < w.Count; k++) if (keys.Contains(w[k]) && TryNumber(w[k + 1], out var z)) w[k + 1] = N(z + up);
                        return Line(w);
                    }).ToList();
        }
    }

    /// <summary>A tendon raised by a length, rounded as its lines are.</summary>
    public static Tendon Raised(Tendon t, double up)
    {
        double Z(double z) => Math.Round(z + up, 9);
        return up == 0 ? t : t with { Datum = Z(t.Datum), Spans = t.Spans.Select(s => s with { ZL = Z(s.ZL), ZC = Z(s.ZC), ZR = Z(s.ZR), ZD = s.ZD is { } d ? Z(d) : null }).ToList() };
    }

    public static List<Tendon> Tendons(StructuralModel m)
    {
        var list = new List<Tendon>();
        foreach (var t in Rows(m, TendonConnect, "TENDON"))
        {
            if (t.Count < 3) continue;
            var name = Unquote(t[1]); var story = Unquote(t[2]);
            var n = (int)D(t, "NUMPTS");
            var at = t.IndexOf("NUMPTS");
            var points = at < 0 ? [] : t.Skip(at + 2).Take(n).Select(Unquote).ToList();
            var plan = new List<double[]>(); var datum = 0.0; var gotZ = false;
            foreach (var h in Rows(m, TendonLayout, "TENDONHL").Where(h => Is(h, name, story) && Value(h, "GLOBALX") is not null))
            {
                double[] p = [D(h, "GLOBALX"), D(h, "GLOBALY")];
                if (!gotZ) { datum = D(h, "GLOBALZ"); gotZ = true; }
                if (plan.Count == 0 || Math.Abs(plan[^1][0] - p[0]) + Math.Abs(plan[^1][1] - p[1]) > 1e-9) plan.Add(p);
            }
            if (plan.Count == 0)
                foreach (var pn in points) if (m.Point(pn) is { } pp) plan.Add([pp.X, pp.Y]);
            if (!gotZ && m.StoryIndex(story) >= 0) datum = m.Elevation(m.StoryIndex(story));
            var spans = Rows(m, TendonProfile, "TENDONVP").Where(v => Is(v, name, story))
                .OrderBy(v => D(v, "SPANNUM"))
                .Select(v =>
                {
                    var type = Value(v, "SPANTYPE") ?? "Reverse Parabola"; double left = D(v, "ZL", datum), right = D(v, "ZR", datum);
                    // What a type has no use for is not in the program's line: its own first values stand for it.
                    var bare = SpanColumns(type);
                    return new TendonSpan(D(v, "L"), D(v, "A", bare == "ABC" ? 0 : 0.1), D(v, "B", bare == "ABC" ? 0 : 0.1), D(v, "C", 0.5), left, D(v, "ZC", bare.Contains('C') ? datum : (left + right) / 2), right, Value(v, "SPANLABEL") ?? "", type,
                        D(v, "D", 0.7), Value(v, "ZD") is null ? null : D(v, "ZD"));
                })
                .ToList();
            var asg = Rows(m, TendonAssigns, "TENDONASSIGN").FirstOrDefault(a => Is(a, name, story));
            TendonJack? jack = null; TendonLoss? loss = null;
            foreach (var l in Rows(m, TendonLoads, "TENDONLOAD").Where(l => Is(l, name, story)))
            {
                if (string.Equals(Value(l, "TYPE"), "Loads", StringComparison.OrdinalIgnoreCase))
                {
                    var end = JackEnds.FirstOrDefault(j => j.E2k.Equals(Value(l, "JACKLOC") ?? "", StringComparison.OrdinalIgnoreCase)).Key ?? "J";
                    jack = new TendonJack(Value(l, "TRANSFERLOADPAT") ?? "", Value(l, "FINALLOADPAT") ?? "", D(l, "JACKSTRESS"), end);
                }
                else if (string.Equals(Value(l, "TYPE"), "Losses", StringComparison.OrdinalIgnoreCase))
                    loss = ReadLoss(l);
            }
            list.Add(new Tendon(name, story, points, plan, datum, spans, asg is null ? "" : Value(asg, "PROPERTY") ?? "",
                asg is null ? 1 : (int)D(asg, "NUMSTRANDS", 1), asg is not null && string.Equals(Value(asg, "BONDED"), "YES", StringComparison.OrdinalIgnoreCase), jack, loss) { Layer = TendonLayers.FirstOrDefault(x => x.Equals(Value(t, "LAYER") ?? "", StringComparison.OrdinalIgnoreCase)) ?? "Other", MinRadius = Value(t, "MINCRADIUS") is null ? null : D(t, "MINCRADIUS") });
        }
        return list;
    }

    /// <summary>The eleven span profiles of ETABS 23.2's Tendon Vertical Profile form, in its list's order (its saves of one tendon with each, 2026-12-31).</summary>
    public static readonly string[] SpanTypes = ["Linear", "Parabola", "Reverse Parabola", "Partial Parabola - Left", "Partial Parabola - Right", "Partial Reverse Parabola - Left", "Partial Reverse Parabola - Right",
        "Harped One Point", "Harped Two Points", "Partial Harp - Left", "Partial Harp - Right"];

    /// <summary>Which of A, B, C and D a span type has, as ETABS's form and text file give them; ZC goes with C and ZD with D.</summary>
    public static string SpanColumns(string type) => type switch
    {
        "Linear" => "AB", "Harped Two Points" => "ABCD", "Partial Parabola - Left" or "Partial Harp - Left" => "B", "Partial Parabola - Right" or "Partial Harp - Right" => "A",
        "Partial Reverse Parabola - Left" or "Partial Reverse Parabola - Right" => "", _ => "ABC",
    };

    /// <summary>A span's numbers as the program's text line gives them: only those its type has.</summary>
    public static IEnumerable<string> SpanWords(TendonSpan s, Func<double, string> number, double datum = 0)
    {
        var has = SpanColumns(s.Type);
        yield return "L"; yield return N(s.Length);
        foreach (var (k, v) in new[] { ('A', s.A), ('B', s.B), ('C', s.C), ('D', s.D) }) if (has.Contains(k)) { yield return k.ToString(); yield return number(v); }
        yield return "ZL"; yield return number(s.ZL - datum);
        if (has.Contains('C')) { yield return "ZC"; yield return number(s.ZC - datum); }
        if (has.Contains('D')) { yield return "ZD"; yield return number((s.ZD ?? MiddleD(s.ZC, s.ZR)) - datum); }
        yield return "ZR"; yield return number(s.ZR - datum);
    }

    /// <summary>A span as the tools give it: its length (0: the rest of the tendon shared out), the depth of the tendon's
    /// centroid below the slab top at its left end, low point and right end, and A, B, C as fractions of its length.</summary>
    /// <param name="Type">One of <see cref="SpanTypes"/>.</param>
    /// <param name="D">Where the second point of a span harped at two points is; <paramref name="DepthD"/> is its depth, half way from the low point to the right end when left out.</param>
    public sealed record SpanInput(double Length, double DepthLeft, double DepthLow, double DepthRight, double A = 0.1, double B = 0.1, double C = 0.5, string Type = "Reverse Parabola", double D = 0.7, double? DepthD = null);

    /// <summary>Adds or replaces a tendon on a story: through plan points (x, y) at the slab top of the story, its profile
    /// span by span, its section and strands, and its jacking and losses.</summary>
    /// <param name="supports">What each support is (ColumnStripSpine, None), for a tendon the program would have found them for itself; null leaves that open.</param>
    public static Tendon SetTendon(StructuralModel m, string name, string story, IReadOnlyList<double[]> plan, IReadOnlyList<SpanInput> spans,
        string section, int strands, bool bonded, TendonJack? jack, TendonLoss? loss, string? layer = null, double? minRadius = null, bool steps = false, IReadOnlyList<string>? supports = null)
    {
        if (supports is not null && supports.Count != spans.Count + 1) throw new ArgumentException("A tendon has a support at each end of each span.");
        if (minRadius is { } rm && !(rm >= 0 && double.IsFinite(rm))) throw new ArgumentException("A tendon's minimum radius is 0 or more.");
        var onLayer = TendonLayers.FirstOrDefault(x => x.Equals(layer is { Length: > 0 } ? layer : "Other", StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("A tendon's layer is Other, A or B.");
        Named(name, "tendon");
        var si = m.StoryIndex(story);
        if (si <= 0) throw new ArgumentException(si == 0 ? "A tendon goes in a slab on a story above the base." : $"There is no story '{story}'.");
        story = m.Stories[si].Name;
        if (plan.Count < 2) throw new ArgumentException("A tendon runs through at least two plan points [x, y].");
        if (plan.Any(p => p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))) throw new ArgumentException("Each tendon point is [x, y].");
        for (var i = 1; i < plan.Count; i++)
            if (Math.Abs(plan[i][0] - plan[i - 1][0]) + Math.Abs(plan[i][1] - plan[i - 1][1]) < 1e-9) throw new ArgumentException("Two tendon points in a row are the same point.");
        if (!TendonSectionList(m).Exists(s => s.Name == section)) throw new ArgumentException($"There is no tendon section '{section}'. Define it first (Define > Tendon Sections).");
        if (strands < 1) throw new ArgumentException("A tendon has 1 strand at least.");
        if (spans.Count == 0) throw new ArgumentException("Give the tendon's profile: one span at least, with the depths of the tendon below the slab top.");
        var datum = m.Elevation(si);
        var draft = new Tendon(name, story, [], plan.Select(p => new[] { p[0], p[1] }).ToList(), datum, [], section, strands, bonded, jack, loss);
        var total = draft.Length;
        var given = spans.Sum(s => Math.Max(0, s.Length));
        var open = spans.Count(s => s.Length <= 0);
        if (given > total * (1 + 1e-6)) throw new ArgumentException($"The spans add up to {N(given)}, more than the tendon's length {N(total)}.");
        if (open == 0 && Math.Abs(given - total) > Math.Max(1e-6, total * 1e-4)) throw new ArgumentException($"The spans add up to {N(given)}; the tendon is {N(total)} long. Give the lengths so they add up, or 0 for a span to take the rest.");
        var share = open == 0 ? 0 : (total - given) / open;
        if (open > 0 && share <= 0) throw new ArgumentException("The spans with a given length already take the whole tendon.");
        var thick = SlabThicknessAt(m, story, plan) ?? 0;
        var made = new List<TendonSpan>();
        for (var i = 0; i < spans.Count; i++)
        {
            var s = spans[i];
            var type = Array.Find(SpanTypes, x => x.Equals(s.Type, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"Span {i + 1}: a span is a {string.Join(" or a ", SpanTypes)}.");
            var has = SpanColumns(type);
            // A type with no low point has it half way, where the table's own columns are grey.
            if (!has.Contains('C')) s = s with { C = 0.5, DepthLow = (s.DepthLeft + s.DepthRight) / 2 };
            var depthD = has.Contains('D') ? s.DepthD ?? (s.DepthLow + s.DepthRight) / 2 : 0;
            foreach (var (v, what) in new[] { (s.DepthLeft, "left"), (s.DepthLow, "low point"), (depthD, "second point"), (s.DepthRight, "right") })
            {
                if (!double.IsFinite(v) || v < 0) throw new ArgumentException($"Span {i + 1}: the depth at the {what} is the distance below the slab top, 0 or more.");
                // ETABS lets a tendon go under the slab, where a beam is under it or beside it (its B1, 2026-12-31): so do the form and the layouts.
                if (!steps && thick > 0 && v > thick) throw new ArgumentException($"Span {i + 1}: the depth at the {what} ({N(v)}) is below the slab, which is {N(thick)} thick.");
            }
            if (!(s.C > 0 && s.C < 1)) throw new ArgumentException($"Span {i + 1}: C (where the low point is, as a fraction of the span) is between 0 and 1.");
            if (!(s.A >= 0 && s.B >= 0 && s.A <= 1 && s.B <= 1)) throw new ArgumentException($"Span {i + 1}: A and B are fractions of the span, from 0 to 1.");
            if (has.Contains('D') ? !(s.D > s.C && s.D < 1 && s.A <= s.C && s.B <= 1 - s.D) : has.Contains('C') && (s.A > s.C || s.B > 1 - s.C))
                throw new ArgumentException(has.Contains('D') ? $"Span {i + 1}: A is from 0 to C, D from C to 1, and B from 0 to 1 - D." : $"Span {i + 1}: A is from 0 to C, and B from 0 to 1 - C.");
            if (type == "Linear" && s.A + s.B > 1) throw new ArgumentException($"Span {i + 1}: A and B together are the span at most.");
            // ETABS keeps a span that starts off the last one's end (Add Support of its form makes one, F1, 2026-12-31); only who asks for it gets one here.
            if (!steps && i > 0 && Math.Abs(spans[i - 1].DepthRight - s.DepthLeft) > 1e-9) throw new ArgumentException($"Span {i + 1} starts at depth {N(s.DepthLeft)} but span {i} ends at {N(spans[i - 1].DepthRight)}: a tendon is continuous.");
            var len = s.Length > 0 ? s.Length : share;
            var label = supports is null ? $"Span {i + 1}" : i == spans.Count - 1 && supports[^1] == "None" ? "Right Cantilever" : i == 0 && supports[0] == "None" ? "Left Cantilever" : $"Span {i + 1}";
            made.Add(new TendonSpan(len, s.A, s.B, s.C, datum - s.DepthLeft, datum - s.DepthLow, datum - s.DepthRight, label, type, s.D, has.Contains('D') ? datum - depthD : null));
        }
        (jack, loss) = CheckedLoads(m, jack, loss);

        minRadius ??= Tendons(m).Find(x => x.Name == name && x.Story == story)?.MinRadius;
        DeleteTendonRows(m, name, story);
        var points = draft.Plan.Select(p => m.PointAt(p[0], p[1]).Name).ToList();
        Section(m, TendonConnect).Lines.Add(Line(["TENDON", Quote(name), Quote(story), "NUMPTS", points.Count.ToString(CultureInfo.InvariantCulture)], points.Select(Quote), ["LAYER", Quote(onLayer == "Other" ? "OTHER" : onLayer)], minRadius is { } least ? ["MINCRADIUS", N(least)] : []));
        var hl = Section(m, TendonLayout).Lines;
        hl.Add(Line(["TENDONHL", Quote(name), Quote(story), "NUMSEGS", (points.Count - 1).ToString(CultureInfo.InvariantCulture)]));
        for (var i = 1; i < draft.Plan.Count; i++)
        {
            hl.Add(Line(["TENDONHL", Quote(name), Quote(story), "SEGMENTNUM", i.ToString(CultureInfo.InvariantCulture), "CURVETYPE", Quote("Straight"), "NUMCURVEPTS", "2"]));
            for (var k = 0; k < 2; k++)
            {
                var p = draft.Plan[i - 1 + k];
                hl.Add(Line(["TENDONHL", Quote(name), Quote(story), "SEGMENTNUM", i.ToString(CultureInfo.InvariantCulture), "POINT", (k + 1).ToString(CultureInfo.InvariantCulture), "GLOBALX", N(p[0]), "GLOBALY", N(p[1]), "GLOBALZ", N(datum)]));
            }
        }
        var vp = Section(m, TendonProfile).Lines;
        for (var i = 0; i < made.Count; i++)
        {
            var s = made[i];
            vp.Add(Line(["TENDONVP", Quote(name), Quote(story), "SPANNUM", (i + 1).ToString(CultureInfo.InvariantCulture), "SPANLABEL", Quote(s.Label), "SPANTYPE", Quote(s.Type)], SpanWords(s, N)));
        }
        Section(m, TendonAssigns).Lines.Add(AssignLine(name, story, section, strands, bonded));
        if (jack is not null) Section(m, TendonLoads).Lines.Add(JackLine(name, story, jack));
        if (loss is not null)
            Section(m, TendonLoads).Lines.Add(Line(LossLine(name, story, loss)));
        if (supports is not null)
        {
            var at = 0.0; var rows = m.TendonSupportPoints ??= [];
            rows.Add(Line(["TENDONSP", Quote(name), Quote(story), "NUMSUPPORTS", supports.Count.ToString(CultureInfo.InvariantCulture)]));
            for (var k = 0; k < supports.Count; k++)
            {
                if (k > 0) at += made[k - 1].Length;
                var s = Math.Min(at, total); var (x, y) = draft.PlanAt(s);
                rows.Add(Line(["TENDONSP", Quote(name), Quote(story), "SUPPNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "SUPPORTTYPE", Quote(supports[k]), "RD", N(s / total), "GLOBALX", N(x), "GLOBALY", N(y), "GLOBALZ", N(k == 0 ? made[0].ZL : made[k - 1].ZR)]));
            }
        }
        return Tendons(m).First(t => t.Name == name && t.Story == story);
    }

    /// <summary>What the supports of a tendon are, in order, where the model has them; null otherwise.</summary>
    public static List<string>? SupportTypes(StructuralModel m, string name, string story) =>
        (m.TendonSupportPoints ?? []).Select(Tokenize).Where(r => r.Count > 2 && Is(r, name, story) && r.Contains("SUPPNUM")).Select(r => Unquote(Value(r, "SUPPORTTYPE") ?? "")).ToList() is { Count: > 1 } list ? list : null;

    /// <summary>A tendon's jacking and losses as the program takes them, or a refusal that says why not.</summary>
    private static (TendonJack?, TendonLoss?) CheckedLoads(StructuralModel m, TendonJack? jack, TendonLoss? loss)
    {
        if (jack is not null)
        {
            foreach (var (p, what) in new[] { (jack.TransferPattern, "transfer"), (jack.FinalPattern, "final") })
            {
                var pat = m.LoadPatterns.Find(x => x.Name == p) ?? throw new ArgumentException($"There is no load pattern '{p}' for the {what} prestress. Add it (type Prestress-{(what == "final" ? "Final" : "Transfer")}).");
                var want = what == "final" ? "Prestress-Final" : "Prestress-Transfer";
                if (!pat.Type.Equals(want, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"The {what} prestress pattern is of type {want}; '{p}' is {pat.Type}.");
            }
            if (!(jack.Stress > 0) || !double.IsFinite(jack.Stress)) throw new ArgumentException("The jacking stress is more than 0.");
            var end = JackEnds.FirstOrDefault(j => j.Key.Equals(jack.End, StringComparison.OrdinalIgnoreCase)).Key ?? throw new ArgumentException("The jack is at the I end, the J end or both: I, J or Both.");
            jack = jack with { End = end };
        }
        if (loss is not null)
        {
            // ETABS writes a tendon's losses with its jacking load (TYPE "Loads" then TYPE "Losses"); losses with no jacking load nothing.
            if (jack is null) throw new ArgumentException("Losses go with the jacking: give the jacking (patterns and stress) too.");
            var method = LossMethods.FirstOrDefault(x => x.Equals(loss.Method, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("The losses are 'Fixed' (stresses), 'Percent' (of the jacking stress) or 'Detailed' (friction, anchor set and long-term stresses).");
            loss = loss with { Method = method };
            double[] all = [loss.Stressing, loss.LongTerm, loss.Curvature, loss.Wobble, loss.AnchorSlip, loss.ElasticShortening, loss.Creep, loss.Shrinkage, loss.Relaxation];
            if (all.Any(v => v < 0 || !double.IsFinite(v))) throw new ArgumentException("The losses are 0 or more.");
            if (method == "Percent" && loss.Stressing + loss.LongTerm >= 100) throw new ArgumentException("The losses add up to 100% or more of the jacking stress.");
            if (method == "Detailed" && jack is not null && loss.ElasticShortening + loss.Creep + loss.Shrinkage + loss.Relaxation >= jack.Stress)
                throw new ArgumentException("The long-term losses add up to the jacking stress or more.");
            if (method == "Fixed" && jack is not null && loss.Stressing + loss.LongTerm >= jack.Stress) throw new ArgumentException("The losses add up to the jacking stress or more.");
        }
        return (jack, loss);
    }

    /// <summary>A tendon's section, strands, bonding, layer, jacking and losses given anew where it is, its plan and profile left as they are
    /// (SAFE's Assign > Tendon and Tendon Loads; Ahmed 2026-12-30).</summary>
    public static Tendon SetTendonAssigns(StructuralModel m, string name, string story, string section, int strands, bool bonded, TendonJack? jack, TendonLoss? loss, string layer)
    {
        var t = Tendons(m).Find(x => x.Name == name && (story.Length == 0 || x.Story.Equals(story, StringComparison.OrdinalIgnoreCase))) ?? throw new ArgumentException($"There is no tendon '{name}'.");
        story = t.Story;
        layer = TendonLayers.FirstOrDefault(x => x.Equals(layer, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("A tendon's layer is Other, A or B.");
        if (!TendonSectionList(m).Exists(s => s.Name == section)) throw new ArgumentException($"There is no tendon section '{section}'. Define it first (Define > Tendon Sections).");
        if (strands < 1) throw new ArgumentException("A tendon has 1 strand at least.");
        (jack, loss) = CheckedLoads(m, jack, loss);
        // Each line takes the old one's place, so the other tendons' stay where they are.
        void Put(string heading, string word, IEnumerable<string> rows)
        {
            var at = Find(m, heading)?.Lines.FindIndex(l => Tokenize(l) is { Count: > 2 } w && w[0] == word && Is(w, name, story)) ?? -1;
            RemoveRows(m, heading, w => w[0] == word && Is(w, name, story));
            var add = rows.ToList(); if (add.Count == 0) return;
            var lines = Section(m, heading).Lines;
            lines.InsertRange(at >= 0 && at <= lines.Count ? at : lines.Count, add);
        }
        Put(TendonAssigns, "TENDONASSIGN", [AssignLine(name, story, section, strands, bonded)]);
        Put(TendonLoads, "TENDONLOAD", [.. jack is null ? [] : new[] { JackLine(name, story, jack) }, .. loss is null ? [] : new[] { Line(LossLine(name, story, loss)) }]);
        if (layer != t.Layer)
        {
            var lines = Section(m, TendonConnect).Lines;
            for (var i = 0; i < lines.Count; i++)
                if (Tokenize(lines[i]) is { Count: > 2 } w && w[0] == "TENDON" && Is(w, name, story))
                {
                    var (at, said) = (w.IndexOf("LAYER"), Quote(layer == "Other" ? "OTHER" : layer));
                    if (at > 0 && at + 1 < w.Count) w[at + 1] = said; else w.AddRange(["LAYER", said]);
                    lines[i] = Line(w);
                }
        }
        return Tendons(m).First(x => x.Name == name && x.Story == story);
    }

    private static string AssignLine(string name, string story, string section, int strands, bool bonded) =>
        Line(["TENDONASSIGN", Quote(name), Quote(story), "PROPERTY", Quote(section), "NUMSTRANDS", strands.ToString(CultureInfo.InvariantCulture), "BONDED", Quote(bonded ? "YES" : "NO")]);

    private static string JackLine(string name, string story, TendonJack jack) =>
        Line(["TENDONLOAD", Quote(name), Quote(story), "TYPE", Quote("Loads"), "TRANSFERLOADPAT", Quote(jack.TransferPattern), "FINALLOADPAT", Quote(jack.FinalPattern),
            "JACKLOC", Quote(JackEnds.First(j => j.Key == jack.End).E2k), "JACKSTRESS", N(jack.Stress)]);

    private static void DeleteTendonRows(StructuralModel m, string name, string story)
    {
        RemoveRows(m, TendonConnect, t => t[0] == "TENDON" && Is(t, name, story));
        RemoveRows(m, TendonLayout, t => t[0] == "TENDONHL" && Is(t, name, story));
        RemoveRows(m, TendonProfile, t => t[0] == "TENDONVP" && Is(t, name, story));
        RemoveRows(m, TendonSupports, t => t[0] == "TENDONSP" && Is(t, name, story));
        if (m.TendonSupportPoints?.RemoveAll(l => Tokenize(l) is { Count: > 2 } t && Is(t, name, story)) > 0 && m.TendonSupportPoints.Count == 0) m.TendonSupportPoints = null;
        RemoveRows(m, TendonAssigns, t => t[0] == "TENDONASSIGN" && Is(t, name, story));
        RemoveRows(m, TendonLoads, t => t[0] == "TENDONLOAD" && Is(t, name, story));
    }

    public static void DeleteTendon(StructuralModel m, string name, string? story = null)
    {
        var hit = Tendons(m).Where(t => t.Name == name && (story is null || string.Equals(t.Story, story, StringComparison.OrdinalIgnoreCase))).ToList();
        if (hit.Count == 0) throw new ArgumentException($"There is no tendon '{name}'{(story is null ? "" : " on " + story)}.");
        foreach (var t in hit) DeleteTendonRows(m, t.Name, t.Story);
    }

    /// <summary>The thickness of the thickest slab on the story under the middle of a plan line, or null when none is there.</summary>
    public static double? SlabThicknessAt(StructuralModel m, string story, IReadOnlyList<double[]> plan, bool decks = true)
    {
        double? best = null;
        var probes = new List<(double, double)>();
        for (var i = 0; i < plan.Count; i++)
        {
            probes.Add((plan[i][0], plan[i][1]));
            if (i > 0) probes.Add(((plan[i][0] + plan[i - 1][0]) / 2, (plan[i][1] + plan[i - 1][1]) / 2));
        }
        foreach (var aa in m.AreaAssigns.Where(a => string.Equals(a.Story, story, StringComparison.OrdinalIgnoreCase)))
        {
            var area = m.Area(aa.Label);
            if (area is null || area.Kind != AreaKind.Floor) continue;
            var poly = area.PointNames.Select(m.Point).Where(p => p is not null).Select(p => (p!.X, p.Y)).ToList();
            if (poly.Count < 3 || !probes.Any(q => Inside(poly, q.Item1, q.Item2))) continue;
            var section = m.ShellSections.Find(s => s.Name == aa.Section); var t = section?.Thickness;
            if (!decks && section?.IsDeck == true) continue;
            if (t is > 0 && (best is null || t > best)) best = t;
        }
        return best;
    }

    private static bool Inside(List<(double X, double Y)> poly, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            // On an edge counts as inside: a tendon along a slab edge is in the slab.
            var (xi, yi) = poly[i]; var (xj, yj) = poly[j];
            var cross = (xj - xi) * (y - yi) - (yj - yi) * (x - xi);
            if (Math.Abs(cross) < 1e-9 && x >= Math.Min(xi, xj) - 1e-9 && x <= Math.Max(xi, xj) + 1e-9 && y >= Math.Min(yi, yj) - 1e-9 && y <= Math.Max(yi, yj) + 1e-9) return true;
            if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }

    // ---- the hyperstatic load case ----

    /// <summary>A hyperstatic load case (Define > Load Cases > Hyperstatic) of a linear static prestress case: the secondary
    /// forces of post-tensioning that slab design uses. Written as ETABS 20 writes it.</summary>
    /// support: Springs (Distributed Springs) or Restraints (Statically Determinant Restraints), null to keep the case's own.
    /// was: the case's name before a rename. SAFE takes any linear static case as the base (Load Case Data - 12, 2026-12-15:
    /// "Ultimate"); ETABS's is of a prestress case.
    public static LoadCase SetHyperstatic(StructuralModel m, string name, string baseCase, double factor = 1, string? support = null, string? was = null)
    {
        Named(name, "load case");
        var b = m.LoadCases.Find(c => c.Name == baseCase) ?? throw new ArgumentException($"There is no load case '{baseCase}'.");
        if (AnalysisDefs.CaseType(b) != "Linear Static") throw new ArgumentException($"A hyperstatic case is made from a linear static case; '{baseCase}' is {AnalysisDefs.CaseType(b)}.");
        if (m.Target != ProgramOptions.Safe && !b.Lines.Any(l => l.Count >= 2 && l[0] == "LOADPAT" && m.LoadPatterns.Find(p => p.Name == Unquote(l[1]))?.Type.StartsWith("Prestress", StringComparison.OrdinalIgnoreCase) == true))
            throw new ArgumentException($"'{baseCase}' has no prestress load pattern in it; a hyperstatic case is of a prestress case.");
        if (!(factor > 0) || !double.IsFinite(factor)) throw new ArgumentException("The scale factor is more than 0.");
        if (support is not (null or "Springs" or "Restraints")) throw new ArgumentException($"A hyperstatic case's support is Springs or Restraints, not '{support}'.");
        var existing = m.LoadCases.Find(c => c.Name == name);
        var renamed = was is not null && was != name ? m.LoadCases.Find(c => c.Name == was && AnalysisDefs.CaseType(c) == "Hyperstatic") ?? throw new ArgumentException($"There is no hyperstatic case '{was}'.") : null;
        if (renamed is not null && existing is not null) throw new ArgumentException($"The name '{name}' is taken.");
        if (existing is not null && AnalysisDefs.CaseType(existing) != "Hyperstatic") throw new ArgumentException($"There is already a {AnalysisDefs.CaseType(existing)} load case '{name}'.");
        if (m.Combos.Exists(c => c.Name == name) || m.LoadPatterns.Exists(p => p.Name == name)) throw new ArgumentException($"The name '{name}' is taken.");
        var c = existing ?? renamed ?? new LoadCase { Name = name };
        if (renamed is not null)
        {
            c.Name = name;
            foreach (var l in m.Combos.SelectMany(x => x.Lines).Where(l => l.Count >= 2 && l[0] == "LOADCASE" && Unquote(l[1]) == was)) l[1] = Quote(name);
        }
        support ??= c.Lines.Select(l => E2kText.Value(l, "HYPERSTATICSUPPORT")).FirstOrDefault(v => v is not null) is { } kept ? Unquote(kept) : "Springs";
        c.Lines = [["TYPE", Quote("Hyperstatic"), "HYPERSTATICCASE", Quote(baseCase), "HYPERSTATICSUPPORT", Quote(support), "HYPERSTATICSF", N(factor)]];
        if (existing is null && renamed is null) m.LoadCases.Add(c);
        return c;
    }

    // ---- design strips ----

    public sealed record Strip(string Name, string Story, string Layer, List<double[]> Plan, double WidthLeft, double WidthRight,
        string DesignType = "Column", bool Design = true, bool IgnorePT = false, string RebarMaterial = "", double Llrf = 1)
    {
        /// <summary>The widths at the strip's end, where they are not the start's (SAFE's End Width Left and Right, the
        /// Strip Object Connectivity table's too).</summary>
        public double? EndLeft { get; init; }
        public double? EndRight { get; init; }
        /// <summary>Each segment's own widths at its start and its end, where they do not go evenly from the strip's start to its end.</summary>
        public IReadOnlyList<(double Left, double Right, double EndLeft, double EndRight)>? Segments { get; init; }
        /// <summary>The covers to the bars' centre when the user gives them (Cover Type User Specified), or null for From Preferences.</summary>
        public (double Top, double Bottom)? Covers { get; init; }
        public double AtEndLeft => EndLeft ?? WidthLeft;
        public double AtEndRight => EndRight ?? WidthRight;

        /// <summary>The widths of each of its segments at its start and its end.</summary>
        public List<(double Left, double Right, double EndLeft, double EndRight)> Parts() => Segments is { } s ? [.. s]
            : [.. Enumerable.Range(1, Math.Max(0, Plan.Count - 1)).Select(i => (WidthAt(i - 1), WidthAt(i)) is var (a, b) ? (a.Left, a.Right, b.Left, b.Right) : default)];

        /// <summary>The widths at one of its points: from the start's to the end's evenly along its length.</summary>
        public (double Left, double Right) WidthAt(int point) => Segments is { } s && point > 0 && point <= s.Count ? (s[point - 1].EndLeft, s[point - 1].EndRight) : Widths(Plan, WidthLeft, WidthRight, AtEndLeft, AtEndRight, point);
    }

    static (double Left, double Right) Widths(IReadOnlyList<double[]> plan, double left, double right, double endLeft, double endRight, int point)
    {
        if (point <= 0) return (left, right);
        if (point >= plan.Count - 1) return (endLeft, endRight);
        double To(int n) { var sum = 0.0; for (var i = 1; i <= n; i++) sum += Math.Sqrt(Math.Pow(plan[i][0] - plan[i - 1][0], 2) + Math.Pow(plan[i][1] - plan[i - 1][1], 2)); return sum; }
        var t = To(plan.Count - 1) is > 0 and var whole ? To(point) / whole : 0;
        return (left + t * (endLeft - left), right + t * (endRight - right));
    }

    /// <summary>The model's design strips: those in its e2k sections and, from Modeler files made before 0.4.54, the hand-drawn ones kept apart.</summary>
    public static List<Strip> Strips(StructuralModel m)
    {
        var list = new List<Strip>();
        var rows = Rows(m, StripGeometry, "STRIP").ToList();
        foreach (var key in rows.Select(r => (Name: Unquote(r[1]), Story: Value(r, "STORY") ?? "")).Distinct())
        {
            var mine = rows.Where(r => Unquote(r[1]) == key.Name && (Value(r, "STORY") ?? "") == key.Story).ToList();
            var plan = new List<double[]>();
            double wl = 0, wr = 0; double? el = null, er = null;
            foreach (var r in mine)
            {
                var pn = Value(r, "POINT");
                if (pn is not null && m.Point(pn) is { } p) plan.Add([p.X, p.Y]);
                if (Value(r, "WALEFT") is not null && wl == 0) { wl = D(r, "WALEFT"); wr = D(r, "WARIGHT"); }
                if (Value(r, "WBLEFT") is not null) { el = D(r, "WBLEFT"); er = D(r, "WBRIGHT"); }
            }
            var ow = Rows(m, StripOverwrites, "SLABSTRIPDESIGNOVERWRITES").FirstOrDefault(o => Is(o, key.Name, key.Story));
            var layer = ow is null ? Guess(key.Name) : Value(ow, "LAYER") ?? Guess(key.Name);
            List<(double Left, double Right, double EndLeft, double EndRight)>? parts = null;
            if (plan.Count > 2 && mine.Count == plan.Count && el is { } wel && er is { } wer)
            {
                parts = [.. Enumerable.Range(1, mine.Count - 1).Select(i => (D(mine[i - 1], "WALEFT"), D(mine[i - 1], "WARIGHT"), D(mine[i], "WBLEFT"), D(mine[i], "WBRIGHT")))];
                bool Near((double L, double R) w, double l, double r) => Math.Abs(w.L - l) + Math.Abs(w.R - r) <= 1e-6 * (wl + wr + wel + wer);
                if (parts.Select((p, i) => Near(Widths(plan, wl, wr, wel, wer, i), p.Left, p.Right) && Near(Widths(plan, wl, wr, wel, wer, i + 1), p.EndLeft, p.EndRight)).All(x => x)) parts = null;
            }
            list.Add(new Strip(key.Name, key.Story, layer, plan, wl, wr,
                // No DESIGNTYPE word with DESIGN "No" is No Design (ETABS 23.2's S1, CPM-SA, 2026-12-14).
                ow is null ? "Column" : Value(ow, "DESIGNTYPE") ?? (string.Equals(Value(ow, "DESIGN"), "No", StringComparison.OrdinalIgnoreCase) ? "No Design" : "Column"),
                ow is null || !string.Equals(Value(ow, "DESIGN"), "No", StringComparison.OrdinalIgnoreCase),
                ow is not null && string.Equals(Value(ow, "IGNOREPT"), "Yes", StringComparison.OrdinalIgnoreCase),
                ow is null ? "" : Value(ow, "REBARMAT") ?? "", ow is null ? 1 : D(ow, "RLLF", 1))
            { EndLeft = el == wl ? null : el, EndRight = er == wr ? null : er, Segments = parts,
                Covers = ow is not null && Value(ow, "COVERTYPE") == "User" ? (D(ow, "COVERTOP"), D(ow, "COVERBOT")) : null });
        }
        foreach (var s in m.Extras?.Strips ?? [])
            if (!list.Exists(x => x.Name == s.Name)) list.Add(new Strip(s.Name, "", s.Layer, s.Points, s.WidthLeft, s.WidthRight));
        return list;
    }

    private static string Guess(string name) => name.StartsWith("CSB", StringComparison.OrdinalIgnoreCase) || name.StartsWith("MSB", StringComparison.OrdinalIgnoreCase) ? "B" : "A";

    /// <summary>Adds or replaces a design strip on a story (ETABS and SAFE: Draw > Draw Design Strips), with its strip
    /// design overwrites (Design > Concrete Slab Design > Strip Overwrites).</summary>
    public static Strip SetStrip(StructuralModel m, string name, string story, string layer, IReadOnlyList<double[]> points, double left, double right,
        string designType = "Column", bool design = true, bool ignorePT = false, string rebarMaterial = "", double llrf = 1, double? endLeft = null, double? endRight = null, (double Top, double Bottom)? covers = null,
        IReadOnlyList<(double Left, double Right, double EndLeft, double EndRight)>? segments = null)
    {
        Named(name, "strip");
        if (covers is var (ctop, cbottom) && !(ctop >= 0 && cbottom >= 0 && double.IsFinite(ctop) && double.IsFinite(cbottom))) throw new ArgumentException("The strip's covers are 0 or more.");
        var (el, er) = (endLeft ?? left, endRight ?? right);
        layer = layer.Trim().ToUpperInvariant() is "A" or "B" or "OTHER" ? layer.Trim().ToUpperInvariant() : throw new ArgumentException("The strip layer is A, B or Other.");
        var si = m.StoryIndex(story);
        if (si < 0) throw new ArgumentException($"There is no story '{story}'.");
        story = m.Stories[si].Name;
        if (points.Count < 2) throw new ArgumentException("A strip runs through at least two points (x, y).");
        if (points.Any(p => p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))) throw new ArgumentException("Each strip point is [x, y].");
        for (var i = 1; i < points.Count; i++)
            if (Math.Abs(points[i][0] - points[i - 1][0]) + Math.Abs(points[i][1] - points[i - 1][1]) < 1e-9) throw new ArgumentException("Two strip points in a row are the same point.");
        if (!double.IsFinite(left) || !double.IsFinite(right) || left < 0 || right < 0) throw new ArgumentException("The strip's widths to the left and right are 0 or more.");
        if (!double.IsFinite(el) || !double.IsFinite(er) || el < 0 || er < 0) throw new ArgumentException("The strip's widths at its end are 0 or more.");
        if (left + right <= 0 || el + er <= 0) throw new ArgumentException("A strip has a width.");
        designType = StripDesignTypes.FirstOrDefault(t => t.Equals(designType.Replace(" Strip", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"The strip design type is one of {string.Join(", ", StripDesignTypes)}.");
        if (rebarMaterial.Length > 0 && m.Materials.Find(x => x.Name == rebarMaterial) is null) throw new ArgumentException($"There is no material '{rebarMaterial}'.");
        if (!(llrf > 0 && llrf <= 1)) throw new ArgumentException("The live load reduction factor is more than 0 and at most 1.");
        // A strip defined again keeps its place in the list, as ETABS keeps a strip whose overwrites change: moved to the
        // end, the same strip read as a change with nothing to save (every-option test 2026-12-14, define_strip design).
        int Place(string heading, string word) => Find(m, heading)?.Lines.FindIndex(l => Tokenize(l) is { Count: > 1 } t && t[0] == word && Unquote(t[1]) == name) ?? -1;
        var (gAt, oAt) = (Place(StripGeometry, "STRIP"), Place(StripOverwrites, "SLABSTRIPDESIGNOVERWRITES"));
        // A strip along a support line has widths of its own at each point (ETABS's E4, 2026-12-31): kept while its points and end widths are.
        if (segments is null && points.Count > 2 && Strips(m).Find(s => s.Name == name) is { Segments: { } had } old && old.Plan.Count == points.Count && old.Plan.Select((p, i) => Same(p, [points[i][0], points[i][1]])).All(x => x)
            && (old.WidthLeft, old.WidthRight, old.AtEndLeft, old.AtEndRight) == (left, right, el, er)) segments = had;
        if (segments is not null && (segments.Count != points.Count - 1 || segments.Any(w => !(w.Left >= 0 && w.Right >= 0 && w.EndLeft >= 0 && w.EndRight >= 0 && w.Left + w.Right > 0 && w.EndLeft + w.EndRight > 0)))) throw new ArgumentException("Give a strip's widths for each of its segments.");
        DeleteStripRows(m, name);
        m.Extras?.Strips.RemoveAll(s => s.Name == name);
        if (m.Extras is not null) ExtrasDefs.Tidy(m);
        var names = points.Select(p => m.PointAt(p[0], p[1]).Name).ToList();
        var g = Section(m, StripGeometry).Lines;
        var rows = new List<string> { Line(["STRIP", Quote(name), "STORY", Quote(story), "NUMSEGS", (names.Count - 1).ToString(CultureInfo.InvariantCulture), "POINT", Quote(names[0]), "WALEFT", N(left), "WARIGHT", N(right), "AUTOWIDEN", Quote("No")]) };
        for (var i = 1; i < names.Count; i++)
        {
            // The end of a segment; where another segment starts there too, its start widths follow (the same widths).
            var (l, r) = Widths(points, left, right, el, er, i);
            var row = new List<string> { "STRIP", Quote(name), "STORY", Quote(story), "POINT", Quote(names[i]), "WBLEFT", N(segments?[i - 1].EndLeft ?? l), "WBRIGHT", N(segments?[i - 1].EndRight ?? r) };
            if (i < names.Count - 1) row.AddRange(["WALEFT", N(segments?[i].Left ?? l), "WARIGHT", N(segments?[i].Right ?? r)]);
            rows.Add(Line(row));
        }
        g.InsertRange(gAt >= 0 && gAt <= g.Count ? gAt : g.Count, rows);
        var rebar = rebarMaterial.Length > 0 ? rebarMaterial : m.Materials.FirstOrDefault(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase))?.Name ?? "";
        // No Design is a strip not designed whose line has no DESIGNTYPE word: ETABS 23.2 wrote CPM-SA (sent No Design,
        // Design No) as LAYER "A" RLLF 1 DESIGN "No" REBARMAT (S1, 2026-12-14).
        var noDesign = designType == "No Design";
        if (noDesign) design = false;
        var ow = new List<string> { "SLABSTRIPDESIGNOVERWRITES", Quote(name), Quote(story), "LAYER", Quote(layer) };
        if (!noDesign) ow.AddRange(["DESIGNTYPE", Quote(designType)]);
        ow.AddRange(["RLLF", N(llrf), "DESIGN", Quote(design ? "Yes" : "No")]);
        // A strip not designed has no IGNOREPT word: ETABS 23.2 wrote CPM-ST3 (Design No, Ignore PT Yes) as DESIGN "No"
        // and REBARMAT next (tonight's E2, 2026-12-14).
        if (design) ow.AddRange(["IGNOREPT", Quote(ignorePT ? "Yes" : "No")]);
        if (rebar.Length > 0) ow.AddRange(["REBARMAT", Quote(rebar)]);
        ow.AddRange(covers is var (above, below) ? ["COVERTYPE", Quote("User"), "COVERTOP", N(above), "COVERBOT", N(below)] : ["COVERTYPE", Quote("Preferences")]);
        var o = Section(m, StripOverwrites).Lines;
        o.Insert(oAt >= 0 && oAt <= o.Count ? oAt : o.Count, Line(ow));
        return Strips(m).First(s => s.Name == name);
    }

    /// <summary>Draw > Reshape Object on a strip: its point at one place goes to another; its widths, layer and design stay.</summary>
    public static void MoveStripPoint(StructuralModel m, string name, double[] from, double[] to)
    {
        var s = Strips(m).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no strip '{name}'.");
        var old = OldPoints(m, s.Plan, from, to, $"The strip {name}");
        var at = m.PointAt(to[0], to[1]).Name;
        if (Find(m, StripGeometry) is { } g) g.Lines = g.Lines.Select(l =>
        {
            var t = Tokenize(l);
            if (t.Count < 2 || t[0] != "STRIP" || Unquote(t[1]) != name) return l;
            for (var i = 2; i + 1 < t.Count; i++) if (t[i] == "POINT" && old.Contains(Unquote(t[i + 1]))) t[i + 1] = Quote(at);
            return Line(t);
        }).ToList();
        foreach (var x in m.Extras?.Strips.Where(x => x.Name == name) ?? [])
            x.Points = x.Points.Select(p => Same(p, from) ? new[] { to[0], to[1] } : p).ToList();
    }

    private static bool Same(double[] p, double[] q) => Math.Abs(p[0] - q[0]) <= ModelEdit.Tolerance * 10 && Math.Abs(p[1] - q[1]) <= ModelEdit.Tolerance * 10;

    /// <summary>The names of the plan points at a place of an object's plan, checked: the object has a point there, and none next
    /// to it is already at the new place.</summary>
    private static HashSet<string> OldPoints(StructuralModel m, List<double[]> plan, double[] from, double[] to, string what)
    {
        if (!plan.Exists(p => Same(p, from))) throw new ArgumentException($"{what} has no point at ({N(from[0])}, {N(from[1])}).");
        for (var i = 0; i < plan.Count; i++)
            if (Same(plan[i], from) && (i > 0 && Same(plan[i - 1], to) || i + 1 < plan.Count && Same(plan[i + 1], to))) throw new ArgumentException($"{what} would have two points in a row at one place.");
        return m.Points.Where(p => Same([p.X, p.Y], from)).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Draw > Reshape Object on a tendon of straight parts: its point at one place goes to another. The profile keeps its
    /// heights; its spans grow or shrink with the tendon's length.</summary>
    public static void MoveTendonPoint(StructuralModel m, string name, double[] from, double[] to)
    {
        var all = Tendons(m).Where(t => t.Name == name).ToList();
        if (all.Count == 0) throw new ArgumentException($"There is no tendon '{name}'.");
        if (all.Count > 1) throw new ArgumentException($"There are {all.Count} tendons named {name}, on {string.Join(", ", all.Select(t => t.Story))}: draw it again on the story you want changed.");
        var was = all[0];
        if (Rows(m, TendonLayout, "TENDONHL").Any(h => Is(h, name, was.Story) && Value(h, "CURVETYPE") is { } c && !c.Equals("Straight", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"The tendon {name} has curved parts in plan: draw it again.");
        var old = OldPoints(m, was.Plan, from, to, $"The tendon {name}");
        var at = m.PointAt(to[0], to[1]).Name;
        void Each(string heading, string word, Action<List<string>> change)
        {
            if (Find(m, heading) is { } s) s.Lines = s.Lines.Select(l =>
            {
                var t = Tokenize(l);
                if (t.Count < 3 || t[0] != word || !Is(t, name, was.Story)) return l;
                change(t);
                return Line(t);
            }).ToList();
        }
        Each(TendonConnect, "TENDON", t => { var n = t.IndexOf("NUMPTS"); for (var i = n + 2; n > 0 && i < t.Count && i < n + 2 + was.Points.Count; i++) if (old.Contains(Unquote(t[i]))) t[i] = Quote(at); });
        Each(TendonLayout, "TENDONHL", t =>
        {
            var (x, y) = (t.IndexOf("GLOBALX"), t.IndexOf("GLOBALY"));
            if (x < 0 || y < 0 || !Same([D(t, "GLOBALX"), D(t, "GLOBALY")], from)) return;
            (t[x + 1], t[y + 1]) = (N(to[0]), N(to[1]));
        });
        var length = Tendons(m).First(t => t.Name == name).Length;
        if (was.Length > 0 && length > 0)
            Each(TendonProfile, "TENDONVP", t => { var i = t.IndexOf("L"); if (i > 0 && i + 1 < t.Count) t[i + 1] = N(D(t, "L") * length / was.Length); });
    }

    private static void DeleteStripRows(StructuralModel m, string name)
    {
        RemoveRows(m, StripGeometry, t => t[0] == "STRIP" && Unquote(t[1]) == name);
        RemoveRows(m, StripOverwrites, t => t[0] == "SLABSTRIPDESIGNOVERWRITES" && Unquote(t[1]) == name);
    }

    public static void DeleteStrip(StructuralModel m, string name)
    {
        if (!Strips(m).Exists(s => s.Name == name)) throw new ArgumentException($"There is no strip '{name}'.");
        DeleteStripRows(m, name);
        m.Extras?.Strips.RemoveAll(s => s.Name == name);
        if (m.Extras is not null) ExtrasDefs.Tidy(m);
    }

    private static void Named(string name, string what)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"Give the {what} a name.");
        if (name.Contains('"')) throw new ArgumentException("A name cannot have a double quote in it.");
    }
    // ---- punching shear overwrites (Design > Concrete Slab Design > Punching Shear Overwrites) ----

    public static readonly string[] PunchingChecks = ["Program Determined", "Yes", "No"];
    // ETABS's own words, as its form and .e2k give them (punching-ultimate P1, P2 and FS26 of pc-captures/tonight,
    // 2026-12-14): an edge or a corner says which one. A bare "Edge" or "Corner" (the Engine's words before 2026-12-16)
    // is still read, but no program file says which edge it is, so the .EDB writer asks for the number.
    public static readonly string[] PunchingLocations = ["Auto", "Interior", "Edge 1", "Edge 2", "Edge 3", "Edge 4", "Corner 1", "Corner 2", "Corner 3", "Corner 4"];
    static readonly string[] PunchingLocationsBefore = ["Edge", "Corner"];
    public static readonly string[] PunchingReinforcements = ["None", "Rebar Ties", "Stud Rails"];
    public static readonly string[] PunchingPatterns = ["Radial", "Orthogonal"];

    /// <summary>A punching shear overwrite at a point (a column or a point load): whether it is checked, the location type, the
    /// critical perimeter (ETABS's own, or one given by its corners about the point: x, y, the corner radius, and 1 when the segment that starts there is null) and the shear
    /// reinforcement (ties or stud rails, their pattern, yield stress, bar diameter and spacing). Depth is the form's User Effective
    /// Depth Value (P4: EFFDEPTH "User" USERDEPTH) and Size its Specified Support/Load Size, x, y and angle in degrees (P7: PERIMETER
    /// "User Size" USERXDIM USERYDIM USERANGLE), both 2026-12-23. As ETABS 23.2 writes it.</summary>
    public sealed record Punching(string Point, string Story, string Check = "Program Determined", string Location = "Auto", List<double[]>? Perimeter = null,
        string Reinforcement = "None", string Pattern = "Radial", double Fy = 0, double Diameter = 0, double Spacing = 0, double? Depth = null, double[]? Size = null, List<PunchOpening>? Openings = null)
    {
        public string Name => Point + "@" + Story;
    }

    /// <summary>An opening given for the punching check alone (Openings: Specified), its centre about the point: a rectangle with
    /// its angle in degrees, or a circle, whose Width is its diameter (ETABS's F6-opening, 2026-12-23).</summary>
    public sealed record PunchOpening(bool Circle, double X, double Y, double Width, double Height = 0, double Angle = 0);

    /// <summary>Whether the point's punching overwrite has openings of its own.</summary>
    public static bool PunchingHasOpenings(StructuralModel m, string point, string story) => Rows(m, PunchingOpenings, "PUNCHINGSHEAROPENINGS").Any(r => Is(r, point, story));

    public static List<Punching> PunchingList(StructuralModel m)
    {
        var list = new List<Punching>();
        foreach (var t in Rows(m, PunchingOverwrites, "PUNCHINGSHEAROVERWRITES"))
        {
            if (t.Count < 3) continue;
            var point = Unquote(t[1]); var story = Unquote(t[2]);
            var corners = Rows(m, PunchingPerimeter, "PUNCHINGSHEARPERIMETER").Where(r => Is(r, point, story)).OrderBy(r => D(r, "POINTNUM"))
                .Select(r => string.Equals(Value(r, "ISNULL"), "Yes", StringComparison.OrdinalIgnoreCase) ? new[] { D(r, "X"), D(r, "Y"), D(r, "RADIUS"), 1 } : [D(r, "X"), D(r, "Y"), D(r, "RADIUS")]).ToList();
            var openings = Rows(m, PunchingOpenings, "PUNCHINGSHEAROPENINGS").Where(r => Is(r, point, story)).OrderBy(r => D(r, "OPENNUM"))
                .Select(r => string.Equals(Value(r, "SHAPE"), "Circle", StringComparison.OrdinalIgnoreCase) ? new PunchOpening(true, D(r, "XOFFSET"), D(r, "YOFFSET"), D(r, "WIDTH"))
                    : new PunchOpening(false, D(r, "XOFFSET"), D(r, "YOFFSET"), D(r, "WIDTH"), D(r, "HEIGHT"), D(r, "ANGLE"))).ToList();
            var user = string.Equals(Value(t, "PERIMETER"), "User Perimeter", StringComparison.OrdinalIgnoreCase);
            list.Add(new Punching(point, story, Value(t, "CHECK") ?? "Program Determined", Value(t, "LOCTYPE") ?? "Auto", user ? corners : null,
                Value(t, "REINFTYPE") ?? "None", Value(t, "REINFPAT") ?? "Radial", D(t, "REINFFY"), D(t, "REINFDIA"), D(t, "REINFSPCG"),
                string.Equals(Value(t, "EFFDEPTH"), "User", StringComparison.OrdinalIgnoreCase) ? D(t, "USERDEPTH") : null,
                string.Equals(Value(t, "PERIMETER"), "User Size", StringComparison.OrdinalIgnoreCase) ? [D(t, "USERXDIM"), D(t, "USERYDIM"), D(t, "USERANGLE")] : null,
                openings.Count > 0 ? openings : null));
        }
        return list;
    }

    private static string OneOf(string[] options, string value, string what) =>
        options.FirstOrDefault(o => o.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The {what} is one of {string.Join(", ", options)}; not '{value}'.");

    public static Punching SetPunching(StructuralModel m, Punching p)
    {
        var level = m.StoryIndex(p.Story);
        if (level < 0) throw new ArgumentException($"There is no story '{p.Story}'.");
        if (level == 0) throw new ArgumentException("Punching is checked in a slab: pick the slab's story, not the base.");
        if (m.Point(p.Point) is null) throw new ArgumentException($"There is no point '{p.Point}'.");
        p = p with
        {
            Story = m.Stories[level].Name, Check = OneOf(PunchingChecks, p.Check, "punching check"), Location = PunchingLocationsBefore.FirstOrDefault(o => o.Equals(p.Location.Trim(), StringComparison.OrdinalIgnoreCase)) ?? OneOf(PunchingLocations, p.Location, "location type"),
            Reinforcement = p.Reinforcement.Trim().Equals("Ties", StringComparison.OrdinalIgnoreCase) ? "Rebar Ties" : OneOf(PunchingReinforcements, p.Reinforcement, "shear reinforcement"), Pattern = OneOf(PunchingPatterns, p.Pattern, "reinforcement pattern"),
        };
        if (p.Perimeter is { } c)
        {
            if (c.Count < 3) throw new ArgumentException("A user perimeter has 3 corners or more, about the point: [[x, y], ...] (with a third number, the corner radius, if it is rounded, and a fourth, 1, if the segment from it is null).");
            if (c.Any(k => k.Length < 2 || k.Any(v => !double.IsFinite(v)) || (k.Length > 2 && k[2] < 0))) throw new ArgumentException("Each corner of the perimeter is x, y and, if it is rounded, its radius (0 or more).");
            p = p with { Perimeter = c.Select(k => k.Length > 3 && k[3] != 0 ? new[] { k[0], k[1], k[2], 1 } : [k[0], k[1], k.Length > 2 ? k[2] : 0]).ToList() };
        }
        if (p.Openings is { } holes)
        {
            if (holes.Any(o => !double.IsFinite(o.X) || !double.IsFinite(o.Y) || !double.IsFinite(o.Angle) || !double.IsFinite(o.Width) || !double.IsFinite(o.Height) || !(o.Width > 0) || (!o.Circle && !(o.Height > 0))))
                throw new ArgumentException("Each opening has its centre's x and y about the point, and a width and height (a rectangle) or a diameter (a circle) more than 0.");
            p = p with { Openings = holes.Count == 0 ? null : holes };
        }
        if (p.Reinforcement != "None" && (!(p.Fy > 0) || !(p.Diameter > 0) || !(p.Spacing > 0)))
            throw new ArgumentException("Shear reinforcement needs its yield stress (fy), bar diameter and spacing, each more than 0.");
        if (p.Depth is { } depth && !(depth > 0 && double.IsFinite(depth))) throw new ArgumentException("The user effective depth is more than 0.");
        if (p.Size is { } size)
        {
            if (p.Perimeter is not null) throw new ArgumentException("Give a specified perimeter or a specified support/load size, not both.");
            if (size.Length is not (2 or 3) || size.Any(v => !double.IsFinite(v)) || !(size[0] > 0) || !(size[1] > 0)) throw new ArgumentException("The support/load size is its x and y dimensions, each more than 0, and its angle in degrees.");
            p = p with { Size = [size[0], size[1], size.Length > 2 ? size[2] : 0] };
        }
        DeletePunching(m, p.Point, p.Story, quiet: true);
        List<string> t = ["PUNCHINGSHEAROVERWRITES", Quote(p.Point), Quote(p.Story), "CHECK", Quote(p.Check), "LOCTYPE", Quote(p.Location),
            "PERIMETER", Quote(p.Perimeter is not null ? "User Perimeter" : p.Size is not null ? "User Size" : "Auto")];
        if (p.Size is { } s) t.AddRange(["USERXDIM", N(s[0]), "USERYDIM", N(s[1]), "USERANGLE", N(s[2])]);
        t.AddRange(["EFFDEPTH", Quote(p.Depth is null ? "Auto" : "User")]);
        if (p.Depth is { } d) t.AddRange(["USERDEPTH", N(d)]);
        t.AddRange(["REINFTYPE", Quote(p.Reinforcement)]);
        if (p.Reinforcement != "None") t.AddRange(["REINFPAT", Quote(p.Pattern), "REINFFY", N(p.Fy), "REINFDIA", N(p.Diameter), "REINFSPCG", N(p.Spacing)]);
        Section(m, PunchingOverwrites).Lines.Add(Line(t));
        if (p.Perimeter is { } corners)
        {
            var lines = Section(m, PunchingPerimeter).Lines;
            for (var i = 0; i < corners.Count; i++)
                lines.Add(Line(["PUNCHINGSHEARPERIMETER", Quote(p.Point), Quote(p.Story), "POINTNUM", (i + 1).ToString(CultureInfo.InvariantCulture),
                    "X", N(corners[i][0]), "Y", N(corners[i][1]), "RADIUS", N(corners[i][2]), "ISNULL", Quote(corners[i].Length > 3 && corners[i][3] != 0 ? "Yes" : "No")]));
        }
        for (var i = 0; i < (p.Openings?.Count ?? 0); i++)
        {
            var o = p.Openings![i];
            List<string> l = ["PUNCHINGSHEAROPENINGS", Quote(p.Point), Quote(p.Story), "OPENNUM", (i + 1).ToString(CultureInfo.InvariantCulture), "SHAPE", Quote(o.Circle ? "Circle" : "Rectangle"),
                "XOFFSET", N(o.X), "YOFFSET", N(o.Y), "WIDTH", N(o.Width)];
            if (!o.Circle) l.AddRange(["HEIGHT", N(o.Height), "ANGLE", N(o.Angle)]);
            Section(m, PunchingOpenings).Lines.Add(Line(l));
        }
        return p;
    }

    public static void DeletePunching(StructuralModel m, string point, string story, bool quiet = false)
    {
        if (!quiet && !PunchingList(m).Exists(x => x.Point == point && string.Equals(x.Story, story, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"There is no punching overwrite at point {point} on {story}.");
        RemoveRows(m, PunchingOverwrites, t => t[0] == "PUNCHINGSHEAROVERWRITES" && Is(t, point, story));
        RemoveRows(m, PunchingPerimeter, t => t[0] == "PUNCHINGSHEARPERIMETER" && Is(t, point, story));
        RemoveRows(m, PunchingOpenings, t => t[0] == "PUNCHINGSHEAROPENINGS" && Is(t, point, story));
    }
    // ---- openings in slabs (Draw > Draw Floor/Wall Openings) ----

    private const string AreaConnect = "AREA CONNECTIVITIES";

    /// <summary>An opening: an area object of type AREA assigned OPENING "Yes", as ETABS 23.2 writes it, on its story.</summary>
    public sealed record Opening(string Name, string Story, List<double[]> Plan);

    private static IEnumerable<(string Line, List<string> Tokens)> OpeningLines(StructuralModel m) =>
        (m.UnparsedLines.GetValueOrDefault(AreaConnect) ?? []).Select(l => (l, Tokenize(l))).Where(x => x.Item2.Count > 3 && x.Item2[0] == "AREA" && x.Item2[2] == "AREA");

    /// <summary>The labels of the openings kept as ETABS's own AREA lines (not in the model's area list).</summary>
    public static HashSet<string> OpeningLineLabels(StructuralModel m) => OpeningLines(m).Select(x => Unquote(x.Tokens[1])).ToHashSet();

    /// <summary>Gives an area that shares its label with other stories' a label of its own, as the program does when it makes an opening of
    /// one wall of a stack: the next "A" label. Its loads and its groups' lines follow it.</summary>
    /// (Not the label of an opening the file has, which is no area in the list: two were called A1 in a SAFE 22.7 model, 2027-01-02.)
    public static void OwnLabel(StructuralModel m, AreaAssign a)
    {
        if (!m.AreaAssigns.Exists(x => x != a && x.Label == a.Label) || m.Area(a.Label) is not { } area) return;
        var (was, now) = (a.Label, ModelEdit.NextName(m.Areas.Select(x => x.Label).Concat(OpeningLineLabels(m)), "A"));
        m.Areas.Add(new AreaObject { Label = now, Kind = AreaKind.Null, PointNames = [.. area.PointNames], StoriesBelow = [.. area.StoriesBelow], Extra = [.. area.Extra] });
        foreach (var l in m.AreaLoads.Where(l => l.Object == was && l.Story == a.Story)) l.Object = now;
        var line = new System.Text.RegularExpressions.Regex(@"(\bAREA\s+)" + System.Text.RegularExpressions.Regex.Escape(E2k.E2kText.Quote(was)) + @"(\s+" + System.Text.RegularExpressions.Regex.Escape(E2k.E2kText.Quote(a.Story)) + ")");
        foreach (var p in m.Passthrough) p.Lines = [.. p.Lines.Select(x => line.Replace(x, g => g.Groups[1].Value + E2k.E2kText.Quote(now) + g.Groups[2].Value))];
        a.Label = now;
    }

    /// <summary>An area assignment that makes the area an opening (OPENING "Yes").</summary>
    public static bool IsOpening(AreaAssign a) => a.Extra.Any(e => Value(e, "OPENING") is { } v && Unquote(v).Equals("Yes", StringComparison.OrdinalIgnoreCase));

    /// <summary>The openings kept as ETABS's own AREA lines, as null areas with their point names (so a wall opening's
    /// corners below the level, with each point's Below, are known: WallOpenings.Divide).</summary>
    public static List<(AreaObject Area, string Story)> OpeningAreas(StructuralModel m)
    {
        var list = new List<(AreaObject, string)>();
        foreach (var (_, t) in OpeningLines(m))
        {
            var name = Unquote(t[1]);
            if (!int.TryParse(t[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || t.Count < 4 + n) continue;
            var below = t.Skip(4 + n).Take(n).Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) ? b : 0).ToList();
            var area = new AreaObject { Label = name, Kind = AreaKind.Null, PointNames = t.Skip(4).Take(n).Select(Unquote).ToList(), StoriesBelow = below };
            foreach (var a in m.AreaAssigns.Where(a => a.Label == name && IsOpening(a))) list.Add((area, a.Story));
        }
        return list;
    }

    /// <summary>The openings' own lines made areas like the others while the joints of all objects are moved (Modify Undeformed Geometry), and back.</summary>
    internal static void OpeningsAsAreas(StructuralModel m)
    {
        foreach (var area in OpeningAreas(m).Select(o => o.Area).DistinctBy(a => a.Label)) m.Areas.Add(area);
        foreach (var (line, t) in OpeningLines(m).ToList())
            if (m.Area(Unquote(t[1])) is not null) m.UnparsedLines[AreaConnect].Remove(line);
    }

    internal static void OpeningsAsLines(StructuralModel m)
    {
        foreach (var area in m.Areas.Where(a => a.Kind == AreaKind.Null && m.AreaAssigns.Exists(x => x.Label == a.Label && IsOpening(x))).ToList())
        {
            m.Areas.Remove(area);
            if (!m.UnparsedLines.TryGetValue(AreaConnect, out var lines)) m.UnparsedLines[AreaConnect] = lines = [];
            lines.Add("AREA " + string.Join(" ", new[] { E2k.E2kText.Quote(area.Label), "AREA", area.PointNames.Count.ToString(CultureInfo.InvariantCulture) }
                .Concat(area.PointNames.Select(E2k.E2kText.Quote)).Concat(area.PointNames.Select((_, k) => area.StoriesBelow.ElementAtOrDefault(k).ToString(CultureInfo.InvariantCulture)))));
        }
    }

    public static List<Opening> Openings(StructuralModel m)
    {
        var list = new List<Opening>();
        foreach (var (_, t) in OpeningLines(m))
        {
            var name = Unquote(t[1]);
            if (!int.TryParse(t[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || t.Count < 4 + n) continue;
            var plan = t.Skip(4).Take(n).Select(pn => m.Point(Unquote(pn))).Where(p => p is not null).Select(p => new[] { p!.X, p.Y }).ToList();
            foreach (var a in m.AreaAssigns.Where(a => a.Label == name && a.Extra.Any(e => Value(e, "OPENING") is { } v && Unquote(v).Equals("Yes", StringComparison.OrdinalIgnoreCase))))
                list.Add(new Opening(name, a.Story, plan));
        }
        // ETABS's own export writes an opening as a floor area marked an opening (AREA "A1" FLOOR 4 ...,
        // AREAASSIGN "A1" "LVL 05-TOC" OPENING "Yes"): 307 of them in Ahmed's real model, 2026-11-27.
        var areas = m.Areas.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in m.AreaAssigns.Where(IsOpening))
            if (areas.TryGetValue(a.Label, out var area) && !list.Any(o => o.Name == a.Label && o.Story == a.Story))
                list.Add(new Opening(a.Label, a.Story, area.PointNames.Select(pn => m.Point(pn)).Where(p => p is not null).Select(p => new[] { p!.X, p.Y }).ToList()));
        return list;
    }

    public static Opening SetOpening(StructuralModel m, string name, string story, IReadOnlyList<double[]> plan)
    {
        Named(name, "opening");
        var level = m.StoryIndex(story);
        if (level <= 0) throw new ArgumentException(level < 0 ? $"There is no story '{story}'." : "An opening is in a floor: pick the slab's story, not the base.");
        story = m.Stories[level].Name;
        if (plan.Count < 3 || plan.Any(p => p.Length < 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))) throw new ArgumentException("An opening has 3 corners or more in plan: [[x, y], ...].");
        var area = 0.0;
        for (var i = 0; i < plan.Count; i++) { var a = plan[i]; var b = plan[(i + 1) % plan.Count]; area += a[0] * b[1] - b[0] * a[1]; }
        if (Math.Abs(area) < 1e-12) throw new ArgumentException("The opening's corners enclose no area.");
        if (m.Areas.Exists(a => a.Label == name) && !OpeningLines(m).Any(x => Unquote(x.Tokens[1]) == name)) throw new ArgumentException($"There is already an area '{name}'; give the opening another name.");
        DeleteOpening(m, name, quiet: true);
        var names = plan.Select(p => m.PointAt(p[0], p[1]).Name).ToList();
        if (!m.UnparsedLines.TryGetValue(AreaConnect, out var lines)) m.UnparsedLines[AreaConnect] = lines = [];
        lines.Add(Line(new List<string> { "AREA", Quote(name), "AREA", names.Count.ToString(CultureInfo.InvariantCulture) }.Concat(names.Select(Quote)).Concat(names.Select(_ => "0"))));
        m.AreaAssigns.Add(new AreaAssign { Label = name, Story = story, Extra = [["OPENING", Quote("Yes")]] });
        return new Opening(name, story, plan.Select(p => new[] { p[0], p[1] }).ToList());
    }

    public static void DeleteOpening(StructuralModel m, string name, bool quiet = false)
    {
        var had = m.UnparsedLines.TryGetValue(AreaConnect, out var lines) && lines.RemoveAll(l => Tokenize(l) is { Count: > 3 } t && t[0] == "AREA" && t[2] == "AREA" && Unquote(t[1]) == name) > 0;
        if (!had && !quiet) throw new ArgumentException($"There is no opening '{name}'.");
        m.AreaAssigns.RemoveAll(a => a.Label == name && a.Extra.Any(e => Value(e, "OPENING") is not null));
    }

    // ---- null lines, slab line releases and slab rebar ----
    // Taken from ETABS 23.2 on Ahmed's PC (2026-11-26, the "J" export of PT-SL Ex001): a null line is LINE "L1" LINE
    // "i" "j" 0 with LINEASSIGN SECTION "NONE"; a slab line release is NOT in the .e2k at all, only in the table "Area
    // Assignments - Slab Line Releases" (UniqueName of the line, ShearL, MomentL, ShearR, MomentR, Yes or No), with no
    // API call; ETABS Plus 23.2 refuses every slab rebar object ("Slab Rebar Object Geometry" and "Slab Rebar Property
    // Assignments" answered 1 with an empty log). So releases and rebar live in the Modeler's own file (.cpm), go into
    // the .f2k in SAFE's tables, and into a running program through its tables.

    private const string LineConnect = "LINE CONNECTIVITIES";

    /// <summary>A null line (Draw > Draw Null Lines): a line with no section, which a slab line release sits on.</summary>
    public sealed record NullLine(string Name, string Story, double[] I, double[] J);

    private static IEnumerable<List<string>> NullLineTokens(StructuralModel m) =>
        (m.UnparsedLines.GetValueOrDefault(LineConnect) ?? []).Select(Tokenize).Where(t => t.Count >= 5 && t[0] == "LINE" && t[2] == "LINE");

    public static List<NullLine> NullLines(StructuralModel m)
    {
        var list = new List<NullLine>();
        foreach (var t in NullLineTokens(m))
        {
            var name = Unquote(t[1]);
            if (m.Point(Unquote(t[3])) is not { } i || m.Point(Unquote(t[4])) is not { } j) continue;
            foreach (var a in m.LineAssigns.Where(a => a.Label == name))
                list.Add(new NullLine(name, a.Story, [i.X, i.Y], [j.X, j.Y]));
        }
        return list;
    }

    public static NullLine SetNullLine(StructuralModel m, string name, string story, double[] i, double[] j)
    {
        Named(name, "null line");
        var level = m.StoryIndex(story);
        if (level <= 0) throw new ArgumentException(level < 0 ? $"There is no story '{story}'." : "A null line for a slab is on the slab's story, not the base.");
        story = m.Stories[level].Name;
        if (i.Length < 2 || j.Length < 2 || !double.IsFinite(i[0] + i[1] + j[0] + j[1])) throw new ArgumentException("A null line goes from [x, y] to [x, y].");
        if (Math.Abs(i[0] - j[0]) + Math.Abs(i[1] - j[1]) < 1e-9) throw new ArgumentException("The null line's two ends are at the same place.");
        if (m.Lines.Exists(l => l.Label == name)) throw new ArgumentException($"There is already a line '{name}' (a beam, column or brace); give the null line another name.");
        // The same null line given again (a release changed on it, the same ends in the same order) stays as it is, with every assignment
        // the file gave it: drawn anew it lost them, and the save into the .EDB refused the line's output stations and
        // other assignments as changes (0.4.115 every-option test, set_slab_line_release moment_right).
        if (NullLines(m).Find(n => n.Name == name && n.Story == story) is { } same && Near(same.I, i) && Near(same.J, j))
            return same;
        // ETABS deletes a line drawn on top of another one, and stops opening the .e2k on a "Log" window to say so
        // ("Following line(s) were duplicated and will be deleted in this model", 0.4.58 full field test).
        if (OnTop(m, name, story, i, j) is { } under)
            throw new ArgumentException($"There is already the line '{under}' from [{i[0]}, {i[1]}] to [{j[0]}, {j[1]}] on {story}; ETABS deletes a line drawn on top of another. Draw the null line where no beam or line is.");
        DeleteNullLine(m, name, quiet: true);
        var a = m.PointAt(i[0], i[1]).Name; var b = m.PointAt(j[0], j[1]).Name;
        if (!m.UnparsedLines.TryGetValue(LineConnect, out var lines)) m.UnparsedLines[LineConnect] = lines = [];
        lines.Add(Line(["LINE", Quote(name), "LINE", Quote(a), Quote(b), "0"]));
        m.LineAssigns.Add(new LineAssign { Label = name, Story = story, Section = "NONE" });
        return new NullLine(name, story, [i[0], i[1]], [j[0], j[1]]);
    }

    /// <summary>The label of a beam or null line (other than <paramref name="name"/>) that already joins these two
    /// plan points on this story, or null.</summary>
    public static string? OnTop(StructuralModel m, string name, string story, double[] i, double[] j)
    {
        static bool At(PlanPoint? p, double[] xy) => p is not null && Math.Abs(p.X - xy[0]) < 1e-6 && Math.Abs(p.Y - xy[1]) < 1e-6;
        bool Same(PlanPoint? p, PlanPoint? q) => (At(p, i) && At(q, j)) || (At(p, j) && At(q, i));
        foreach (var l in m.Lines)
            if (l.Label != name && l.StoriesBelowI == 0 && Same(m.Point(l.PointI), m.Point(l.PointJ)) && m.LineOn(l.Label, story) is not null)
                return l.Label;
        foreach (var n in NullLines(m))
            if (n.Name != name && n.Story == story && ((Near(n.I, i) && Near(n.J, j)) || (Near(n.I, j) && Near(n.J, i))))
                return n.Name;
        return null;
    }

    private static bool Near(double[] p, double[] q) => Math.Abs(p[0] - q[0]) < 1e-6 && Math.Abs(p[1] - q[1]) < 1e-6;

    public static void DeleteNullLine(StructuralModel m, string name, bool quiet = false)
    {
        var had = m.UnparsedLines.TryGetValue(LineConnect, out var lines) && lines.RemoveAll(l => Tokenize(l) is { Count: >= 5 } t && t[0] == "LINE" && t[2] == "LINE" && Unquote(t[1]) == name) > 0;
        if (!had && !quiet) throw new ArgumentException($"There is no null line '{name}'.");
        if (had) m.LineAssigns.RemoveAll(a => a.Label == name);
        DeleteLineRelease(m, name, quiet: true);
    }

    /// <summary>The null lines nothing stands on any more go with their story, as beams do (2026-12-31: the top story deleted
    /// with a slab line release on it could not be saved, "only in the Engine: LINE").</summary>
    public static void DropNullLines(StructuralModel m)
    {
        if (!m.UnparsedLines.TryGetValue(LineConnect, out var lines)) return;
        lines.RemoveAll(l => Tokenize(l) is { Count: >= 5 } t && t[0] == "LINE" && t[2] == "LINE" && !m.LineAssigns.Exists(a => a.Label == Unquote(t[1])));
    }

    /// <summary>Which of a slab line release's four actions are released, on the line's left and right.</summary>
    public sealed record LineRelease(string Line, string Story, bool ShearLeft, bool MomentLeft, bool ShearRight, bool MomentRight);

    /// <summary>The table a running ETABS or SAFE takes slab line releases in (ETABS 23.2's field keys). The Modeler keeps
    /// the row on the null line's assignment (<see cref="AssignTables"/>), so the .cpm, Excel and the program's tables carry it.</summary>
    public const string LineReleaseTable = "Area Assignments - Slab Line Releases";

    private static bool Yes(IReadOnlyDictionary<string, string> r, string k) => r.TryGetValue(k, out var v) && v.Equals("Yes", StringComparison.OrdinalIgnoreCase);

    public static List<LineRelease> LineReleases(StructuralModel m) =>
        m.LineAssigns.Where(a => a.Tables?.ContainsKey(LineReleaseTable) == true).Select(a => AssignTables.Row(a, LineReleaseTable) is var r
            ? new LineRelease(a.Label, a.Story, Yes(r, "ShearL"), Yes(r, "MomentL"), Yes(r, "ShearR"), Yes(r, "MomentR")) : null!).ToList();

    /// <summary>The row of a release as the program's table takes it.</summary>
    public static Dictionary<string, string> LineReleaseRow(LineRelease r, string uniqueName) => new(StringComparer.Ordinal)
    {
        ["UniqueName"] = uniqueName, ["ShearL"] = YesNo(r.ShearLeft), ["MomentL"] = YesNo(r.MomentLeft), ["ShearR"] = YesNo(r.ShearRight), ["MomentR"] = YesNo(r.MomentRight),
    };

    private static string YesNo(bool b) => b ? "Yes" : "No";

    public static LineRelease SetLineRelease(StructuralModel m, LineRelease r)
    {
        var line = NullLines(m).Find(l => l.Name == r.Line) ?? throw new ArgumentException($"There is no null line '{r.Line}'. A slab line release sits on a null line: draw one first (points from and to).");
        if (!(r.ShearLeft || r.MomentLeft || r.ShearRight || r.MomentRight)) throw new ArgumentException("Release at least one of shear or moment, on the left or the right.");
        r = r with { Story = line.Story };
        var row = LineReleaseRow(r, "");
        row.Remove("UniqueName");
        AssignTables.Set(m.LineAssigns.First(a => a.Label == r.Line && a.Story == r.Story), new Dictionary<string, List<Dictionary<string, string>>> { [LineReleaseTable] = [row] });
        return r;
    }

    public static void DeleteLineRelease(StructuralModel m, string line, bool quiet = false)
    {
        var had = false;
        foreach (var a in m.LineAssigns.Where(a => a.Label == line && a.Tables?.ContainsKey(LineReleaseTable) == true))
        {
            a.Tables!.Remove(LineReleaseTable);
            if (a.Tables.Count == 0) a.Tables = null;
            had = true;
        }
        if (!had && !quiet) throw new ArgumentException($"There is no slab line release on '{line}'.");
    }

    private static List<Dictionary<string, string>> KeptRows(StructuralModel m, string key, bool make)
    {
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        if (m.Kept.TryGetValue(key, out var rows)) return rows;
        rows = [];
        if (make) m.Kept[key] = rows;
        return rows;
    }

    /// <summary>
    /// A slab rebar object (Draw > Draw Slab Rebar): a band of bars from (X1, Y1) to (X2, Y2) on a story, its widths
    /// left and right of that line, its vertical offset from the slab top (negative below it) and its layer, with the bar size,
    /// rebar material and either a number of bars or a most spacing. As ETABS 23.2's table keys name the fields.
    /// </summary>
    public sealed record SlabRebar(string Name, string Story, double[] From, double[] To, double WidthLeft, double WidthRight, double VerticalOffset, string Layer,
        string BarSize, string Material, int TotalBars, double MaxSpacing);

    public const string SlabRebarKept = "model|SLAB REBAR";
    public const string SlabRebarGeometryTable = "Slab Rebar Object Geometry";
    public const string SlabRebarPropertyTable = "Slab Rebar Property Assignments";

    private static double Num(Dictionary<string, string> r, string k) => TryNumber(r.GetValueOrDefault(k), out var d) ? d : 0;

    public static List<SlabRebar> SlabRebars(StructuralModel m) =>
        KeptRows(m, SlabRebarKept, false).Select(r => new SlabRebar(r.GetValueOrDefault("Name", ""), r.GetValueOrDefault("Story", ""), [Num(r, "X1"), Num(r, "Y1")], [Num(r, "X2"), Num(r, "Y2")],
            Num(r, "WidthLeft"), Num(r, "WidthRight"), Num(r, "VertOffset"), r.GetValueOrDefault("Layer", ""), r.GetValueOrDefault("RebarSize", ""), r.GetValueOrDefault("Material", ""),
            (int)Num(r, "TotalBars"), Num(r, "MaxSpacing"))).ToList();

    /// <summary>The two rows of a slab rebar object as the program's tables take them (geometry, then bars), by field key.</summary>
    public static (Dictionary<string, string> Geometry, Dictionary<string, string> Bars) SlabRebarRows(SlabRebar b) =>
        (new(StringComparer.Ordinal)
        {
            ["Name"] = b.Name, ["Story"] = b.Story, ["X1"] = N(b.From[0]), ["Y1"] = N(b.From[1]), ["X2"] = N(b.To[0]), ["Y2"] = N(b.To[1]),
            ["VertOffset"] = N(b.VerticalOffset), ["WidthLeft"] = N(b.WidthLeft), ["WidthRight"] = N(b.WidthRight), ["Layer"] = b.Layer,
        },
        b.TotalBars > 0
            ? new(StringComparer.Ordinal) { ["Name"] = b.Name, ["RebarSize"] = b.BarSize, ["Material"] = b.Material, ["BarNumType"] = "Total Bars", ["TotalBars"] = b.TotalBars.ToString(CultureInfo.InvariantCulture) }
            : new(StringComparer.Ordinal) { ["Name"] = b.Name, ["RebarSize"] = b.BarSize, ["Material"] = b.Material, ["BarNumType"] = "Max Spacing", ["MaxSpacing"] = N(b.MaxSpacing) });

    public static SlabRebar SetSlabRebar(StructuralModel m, SlabRebar b)
    {
        Named(b.Name, "slab rebar");
        var level = m.StoryIndex(b.Story);
        if (level <= 0) throw new ArgumentException(level < 0 ? $"There is no story '{b.Story}'." : "Slab rebar is in a slab: pick the slab's story, not the base.");
        b = b with { Story = m.Stories[level].Name };
        if (b.From.Length < 2 || b.To.Length < 2 || !double.IsFinite(b.From[0] + b.From[1] + b.To[0] + b.To[1]) || Math.Abs(b.From[0] - b.To[0]) + Math.Abs(b.From[1] - b.To[1]) < 1e-9)
            throw new ArgumentException("Slab rebar goes from [x, y] to another [x, y].");
        if (!(b.WidthLeft >= 0) || !(b.WidthRight >= 0) || b.WidthLeft + b.WidthRight <= 0) throw new ArgumentException("The band's widths left and right are 0 or more, and not both 0.");
        // SAFE keeps the offset as its form gives it, -2 in below the slab top by default (Ehab's SAFE 20.1 slab rebar saves,
        // issue 784, 2026-12-21), so a SAFE model takes a negative one as SAFE does.
        // Either sign: drawn in SAFE or in ETABS Ultimate a bar 50 below the top is -50 (ULT4, 2026-12-30), sent by ETABS's table it stays as given (RB1).
        if (!double.IsFinite(b.VerticalOffset)) throw new ArgumentException("The vertical offset (from the slab top to the middle of the bars, negative below it) is a number.");
        if (b.BarSize.Length == 0) throw new ArgumentException("Give the bar size (a rebar of Define > Reinforcing Bar Sizes).");
        if (DefineTables.RebarSizes(m) is { Count: > 0 } sizes && !sizes.Exists(x => x.Name == b.BarSize))
            throw new ArgumentException($"There is no bar size '{b.BarSize}'. The model's: {string.Join(", ", sizes.Select(x => x.Name))}.");
        if (!m.Materials.Exists(x => x.Name == b.Material && x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"There is no rebar material '{b.Material}'. The model's: {string.Join(", ", m.Materials.Where(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name))}.");
        if ((b.TotalBars > 0) == (b.MaxSpacing > 0)) throw new ArgumentException("Give either the number of bars (total_bars) or their most spacing (max_spacing), not both.");
        DeleteSlabRebar(m, b.Name, quiet: true);
        var (g, bars) = SlabRebarRows(b);
        foreach (var (k, v) in bars) if (k != "Name") g[k] = v;
        KeptRows(m, SlabRebarKept, true).Add(g);
        return b;
    }

    public static void DeleteSlabRebar(StructuralModel m, string name, bool quiet = false)
    {
        var rows = KeptRows(m, SlabRebarKept, false);
        if (rows.RemoveAll(r => r.GetValueOrDefault("Name") == name) == 0 && !quiet) throw new ArgumentException($"There is no slab rebar '{name}'.");
        if (rows.Count == 0) m.Kept?.Remove(SlabRebarKept);
    }
}
