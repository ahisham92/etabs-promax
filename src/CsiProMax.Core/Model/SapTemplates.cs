using System.Globalization;
using CsiProMax.S2k;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's File > New Model templates past Blank, Grid Only and Beam: 2D Trusses, 3D Trusses, 2D Frames, 3D Frames,
/// Wall, Flat Slab, Shells, Staircases and Storage Structures. Each builds its joints, frames, shells and restraints in
/// 3D (SAP2000 has no stories) and puts them into the model the way the .s2k reader does: the Z levels are Z grid lines
/// (Z1, Z2, ...), a joint between two levels sits below the one above it, and each member goes on the level of its top
/// end, so a template's model goes out to SAP2000 and comes back the same (Ahmed 2026-12-04: "the modelling itself and
/// going into the csi program should be complete").
/// The types and boxes are those CSI's SAP2000 help lists for each template form. The help does not draw the geometry,
/// so where a pattern (which way a diagonal runs, where the restraints go) is the usual one rather than one checked in
/// SAP2000, the code says so. Lengths are in metres, angles in degrees.
/// </summary>
public static class SapTemplates
{
    /// <summary>The template keys, as the new_model tool takes them.</summary>
    public static readonly string[] Kinds =
        ["sap_beam", "sap_2d_trusses", "sap_3d_trusses", "sap_2d_frames", "sap_3d_frames", "sap_wall", "sap_flat_slab", "sap_shells", "sap_staircases", "sap_storage", SapUnderground.Kind, SapPipesPlates.Kind, SapSolids.Kind];

    /// <summary>Each template's types, as its form's type list has them.</summary>
    public static readonly Dictionary<string, string[]> Types = new()
    {
        ["sap_beam"] = ["Beam"],
        ["sap_2d_trusses"] = ["Sloped Truss", "Vertical Truss", "Pratt Truss"],
        ["sap_3d_trusses"] = ["Roof Truss", "Transmission Tower 1", "Transmission Tower 2", "Transmission Tower 3", "Transmission Tower 4"],
        ["sap_2d_frames"] = ["Portal", "Braced (Concentric)", "Braced (Eccentric)"],
        ["sap_3d_frames"] = ["Open Frame Building", "Perimeter Frame Building", "Beam-Slab Building", "Flat Plate Building"],
        ["sap_wall"] = ["Shear Wall"],
        ["sap_flat_slab"] = ["Slab"],
        ["sap_shells"] = ["Cylinder", "Barrel Shell", "Multi-Bay Cylindrical Shell", "Hyperbolic Paraboloid", "Partial Sphere", "Spherical Dome", "Parabolic Dome"],
        ["sap_staircases"] = ["Staircase 1", "Staircase 2", "Spiral Staircase"],
        ["sap_storage"] = ["Water Tower Type 1", "Water Tower Type 2", "Circular Silo"],
        [SapUnderground.Kind] = SapUnderground.Types,
        [SapPipesPlates.Kind] = SapPipesPlates.Types,
        [SapSolids.Kind] = SapSolids.Types,
    };

    /// <summary>What the template form holds: its type, its boxes by key (lengths in m, angles in degrees), its section
    /// lists by key (chords, braces, beams, columns, areas), the Restraints and Gridlines boxes, and for Storage
    /// Structures the Elevation/Diameter rows, for transmission towers the Elevation/Width rows.</summary>
    public sealed class Form
    {
        public string Kind { get; set; } = "";
        public string Type { get; set; } = "";
        public string Title { get; set; } = "Model";
        public Dictionary<string, double> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Sections { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Restraints { get; set; } = true;
        public bool Gridlines { get; set; } = true;
        public List<(double Elevation, double Size)> Profile { get; set; } = [];
        /// <summary>For transmission towers, each row's a[H] and b[W], beside Profile.</summary>
        public List<(double A, double B)> Fractions { get; set; } = [];
        /// <summary>Locate Origin...: where the template's origin stands in the model and how it is turned (X, Y, Z in m,
        /// about global Z, Y, X in degrees); nothing for the model's own origin.</summary>
        public double[]? Origin { get; set; }
        /// <summary>Use Custom Grid Spacing and Locate, Edit Grid...: where the template's own lines along X, Y and Z stand instead
        /// (in m, as many as it has; nothing for the ones left even). Its members go with their lines.</summary>
        public (double[]? X, double[]? Y, double[]? Z)? Grid { get; set; }
        /// <summary>The model the template is added to (Edit > Add to Model From Template): its sections are the ones picked.</summary>
        public StructuralModel? Host { get; set; }
        /// <summary>Puts the sections defined with the form's "+" into a new model made without a start file, before the template picks them.</summary>
        public Action<StructuralModel>? Define { get; set; }
        /// <summary>The host is a new model started from another file's definitions: "Default" is then its first section.</summary>
        public bool Fresh { get; set; }

        internal double N(string key, double fallback) => Values.TryGetValue(key, out var v) && double.IsFinite(v) ? v : fallback;
        internal int Count(string key, int fallback, int least = 1)
        {
            var v = N(key, fallback);
            if (Math.Abs(v - Math.Round(v)) > 1e-9 || v < least) throw new ArgumentException($"{Label(key)} is a whole number, {least} or more.");
            return (int)Math.Round(v);
        }
        internal double Len(string key, double fallback)
        {
            var v = N(key, fallback);
            if (!(v > 0)) throw new ArgumentException($"{Label(key)} must be above 0.");
            return v;
        }
        private static string Label(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('_', ' ');
    }

    public static StructuralModel Build(Form f)
    {
        var kind = Kinds.FirstOrDefault(k => k.Equals(f.Kind, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"The SAP2000 template is one of {string.Join(", ", Kinds)}, not '{f.Kind}'.");
        var types = Types[kind];
        var type = types.FirstOrDefault(t => t.Equals(f.Type, StringComparison.OrdinalIgnoreCase)) ?? (string.IsNullOrWhiteSpace(f.Type) ? types[0]
            : throw new ArgumentException($"The {kind[4..].Replace('_', ' ')} type is one of {string.Join(", ", types)}, not '{f.Type}'."));
        // These two are built from SAP2000's own tables of each default model.
        if (kind == SapUnderground.Kind) return SapUnderground.Build(f, type);
        if (kind == SapPipesPlates.Kind) return SapPipesPlates.Build(f, type);
        var m = ModelEdit.New(string.IsNullOrWhiteSpace(f.Title) ? "Model" : f.Title.Trim());
        m.Target = "sap2000";
        f.Define?.Invoke(m);
        var g = new Geo();
        string Sec(string key, string fallback, bool shell)
        {
            // Added to a model, the lists hold that model's own sections (pictured 2026-12-22: FSEC1, no Default).
            if (f.Host is { } host)
            {
                var pick = f.Sections.TryGetValue(key, out var p) ? p.Trim() : "";
                if (f.Fresh && (pick.Length == 0 || pick.Equals("Default", StringComparison.OrdinalIgnoreCase)))
                    pick = (shell ? host.ShellSections.Select(x => x.Name) : host.FrameSections.Select(x => x.Name)).FirstOrDefault(n => n != "None")
                        ?? throw new ArgumentException($"The model it starts from has no {(shell ? "area" : "frame")} section for the {key}: define one there first.");
                if (pick.Length == 0) throw new ArgumentException($"Pick a section for the {key}.");
                if (shell && host.ShellSections.Find(x => x.Name == pick) is { } hs) { if (!m.ShellSections.Exists(x => x.Name == pick)) m.ShellSections.Add(hs); }
                else if (!shell && host.FrameSections.Find(x => x.Name == pick) is { } hf) { if (!m.FrameSections.Exists(x => x.Name == pick)) m.FrameSections.Add(hf); }
                else throw new ArgumentException($"The model has no {(shell ? "area" : "frame")} section '{pick}'.");
                return pick;
            }
            var name = f.Sections.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s) && !s.Equals("Default", StringComparison.OrdinalIgnoreCase) ? s.Trim() : fallback;
            if (shell ? !m.ShellSections.Exists(x => x.Name == name) : !m.FrameSections.Exists(x => x.Name == name))
                throw new ArgumentException($"The model has no {(shell ? "area" : "frame")} section '{name}'.");
            return name;
        }
        switch (kind)
        {
            case "sap_beam":
            {
                // The Beam form: Number of Spans of Span Length along X from the origin, as the Engine's New Model > Beam
                // makes it; the first support a pin, the others rollers. Its place about the origin is UNVERIFIED (no save).
                var beams = Sec("beams", "SteelBm", false); var spans = f.Count("spans", 2); var length = f.Len("span_length", 6);
                var at = Enumerable.Range(0, spans + 1).Select(k => g.J(k * length, 0, 0)).ToList();
                for (var k = 0; k < spans; k++) g.F(at[k], at[k + 1], beams);
                for (var k = 0; k <= spans; k++) g.Hold(at[k], k == 0 ? Pin2D : Roller2D);
                g.GridX(Enumerable.Range(0, spans + 1).Select(k => k * length));
                break;
            }
            case "sap_2d_trusses": Truss2D(g, f, type, Sec("chords", "SteelBm", false), Sec("braces", "SteelCol", false)); break;
            case "sap_3d_trusses": Truss3D(g, f, type, Sec("chords", "SteelCol", false), Sec("braces", "SteelBm", false)); break;
            case "sap_2d_frames": Frame2D(g, f, type, Sec("beams", "SteelBm", false), Sec("columns", "SteelCol", false), type == "Portal" ? "" : Sec("braces", "SteelBm", false)); break;
            case "sap_3d_frames":
                Frame3D(g, f, type, type == "Flat Plate Building" ? "" : Sec("beams", "SteelBm", false), Sec("columns", "SteelCol", false),
                    type is "Beam-Slab Building" or "Flat Plate Building" ? Sec("areas", "Slab1", true) : ""); break;
            case "sap_wall": Wall(g, f, Sec("areas", "Wall1", true)); break;
            case "sap_flat_slab": FlatSlab(g, f, Sec("areas", "Slab1", true)); break;
            case "sap_shells": Shells(g, f, type, Sec("areas", "Slab1", true), type == "Hyperbolic Paraboloid" ? Sec("columns", "SteelCol", false) : ""); break;
            case "sap_staircases": Stairs(g, f, type, Sec("areas", "Slab1", true)); break;
            case SapSolids.Kind:
            {
                var s = SapSolids.Make(f, type);
                var at = s.Joints.Select(p => g.J(p.X, p.Y, p.Z)).ToArray();
                g.Solids.AddRange(s.Solids.Select(c => c.Select(k => at[k]).ToArray()));
                foreach (var (k, dofs) in s.Held) g.Hold(at[k], dofs);
                g.Named = (s.Arch, s.GridX, s.GridY); g.Levels.AddRange(s.Levels);
                break;
            }
            case "sap_storage": Storage(g, f, type, Sec("areas", "Wall1", true)); break;
        }
        if (!f.Restraints) g.Restraints.Clear();
        if (f.Grid is { } lines)
        {
            if (!(kind is "sap_beam" or "sap_2d_frames" or "sap_3d_frames" or "sap_wall" or "sap_flat_slab" || type is "Sloped Truss" or "Vertical Truss" or "Roof Truss")) throw new ArgumentException($"{type} has no Use Custom Grid Spacing and Locate in SAP2000.");
            g.Regrid(lines.X, lines.Y, lines.Z);
        }
        if (f.Host is null && Placed(f.Origin)) g.Place(f.Origin!);
        g.Into(m, f.Gridlines);
        if (g.Solids.Count > 0)
            SapOtherObjects.AddSolids(m, [.. g.Solids.Select(s => s.Select(j => g.Point(j)).Select(p => new[] { p.X, p.Y, p.Z }).ToArray())], SapSolids.Property(m, f));
        return m;
    }

    /// <summary>Whether Locate Origin... moves or turns the template.</summary>
    internal static bool Placed(double[]? o) => o is not null && o.Any(v => Math.Abs(v) > 1e-12);

    /// <summary>A point of the template where Locate Origin... puts it. Only one of the three rotations at a time: no SAP2000
    /// save shows in which order it turns about two of them, so two together are refused by name.</summary>
    internal static Func<(double X, double Y, double Z), (double X, double Y, double Z)> At(double[] o)
    {
        if (o.Length != 6 || o.Any(v => !double.IsFinite(v))) throw new ArgumentException("The origin is [X, Y, Z, about Z, about Y, about X].");
        if (o.Skip(3).Count(v => Math.Abs(v) > 1e-12) > 1) throw new ArgumentException("Locate Origin...: give one rotation at a time. SAP2000's order of two rotations together has not been checked yet.");
        double cz = Math.Cos(o[3] * Math.PI / 180), sz = Math.Sin(o[3] * Math.PI / 180), cy = Math.Cos(o[4] * Math.PI / 180), sy = Math.Sin(o[4] * Math.PI / 180), cx = Math.Cos(o[5] * Math.PI / 180), sx = Math.Sin(o[5] * Math.PI / 180);
        return p =>
        {
            var (x, y, z) = p;
            (y, z) = (y * cx - z * sx, y * sx + z * cx);
            (x, z) = (x * cy + z * sy, -x * sy + z * cy);
            (x, y) = (x * cz - y * sz, x * sz + y * cz);
            return (x + o[0], y + o[1], z + o[2]);
        };
    }

    /// <summary>The rows of a coordinate system at <paramref name="o"/> and of a template's grid lines in it, as Define >
    /// Coordinate Systems/Grids keeps them.</summary>
    private static void System(StructuralModel m, string name, double[] o, IEnumerable<(string Dir, string Id, double At)> given)
    {
        // Lines along R and T are a cylindrical system's, a T line by its angle (Solid Models' arches, 2027-01-02).
        var lines = given.ToList();
        var cylindrical = lines.Exists(l => l.Dir is "R" or "T");
        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        var t = m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        List<Dictionary<string, string>> Of(string table) => t.TryGetValue(table, out var rows) ? rows : t[table] = [];
        if (!name.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) Of("Coordinate Systems").Add(new() { ["Name"] = name, ["Type"] = cylindrical ? "Cylindrical" : "Cartesian", ["X"] = N(o[0]), ["Y"] = N(o[1]), ["Z"] = N(o[2]), ["AboutZ"] = N(o[3]), ["AboutY"] = N(o[4]), ["AboutX"] = N(o[5]) });
        Of("Grid Lines").AddRange(lines.Select(l => new Dictionary<string, string> { ["CoordSys"] = name, ["AxisDir"] = l.Dir, ["GridID"] = l.Id, [l.Dir == "T" ? "TAngle" : "XRYZCoord"] = N(l.At), ["LineType"] = "Primary",
            ["LineColor"] = "Gray8Dark", ["Visible"] = "Yes", ["BubbleLoc"] = l.Dir is "Y" or "T" ? "Start" : "End", ["AllVisible"] = "Yes", ["BubbleSize"] = "1.25" }));
    }

    /// <summary>
    /// SAP2000 26.3's Edit > Add to Model From Template (pictured 2026-12-22): the template's joints, frames and areas with
    /// their releases, meshes and restraints added to the model at the origin given, on the model's own sections. A joint
    /// the model has at a place is used (its own restraint stays; Underground Concrete's takes its place, as SAP2000 26.3 left U1 U2 U3
    /// of a 3-Sided Bridge where a frame was fixed and where a Riser's corner was held U2 U3, 2027-01-02). Its grid lines go into a new coordinate system, so the
    /// model's own grid stays as it is. Answers the model and how many joints, frames and areas were added.
    /// </summary>
    public static (StructuralModel Model, int Joints, int Frames, int Areas, string System) AddTo(StructuralModel m, Form f)
    {
        f.Host = m;
        var origin = (f.Origin ?? new double[6]).ToArray();
        var made = Build(f);
        // The template is made in kN and m; a model in other units takes it in those, with its place.
        if (!ModelUnits.Same(made.Units, m.Units))
        {
            made = ModelUnits.Convert(made, m.Units);
            for (var i = 0; i < 3; i++) origin[i] = m.FromMetres(origin[i]);
        }
        // The pipe has its own Locate Component form, whose turns are not the coordinate systems', and is built where that puts it.
        var place = f.Kind.Equals(SapPipesPlates.Kind, StringComparison.OrdinalIgnoreCase) ? p => p : At(origin);
        var template = new SapSheet(S2kWriter.Write(made).Text);
        var written = S2kWriter.Write(m).Text;
        var sheet = new SapSheet(written);
        var tol = SapFoundations.Tolerance(m);
        // The model's joints by rounded place, so a large template on a large model stays quick.
        static (long, long, long) Cell(double[] p, double tol) => ((long)Math.Round(p[0] / tol), (long)Math.Round(p[1] / tol), (long)Math.Round(p[2] / tol));
        var there = new Dictionary<(long, long, long), string>();
        foreach (var (name, p) in sheet.Joints) there.TryAdd(Cell(p, tol), name);
        var held = sheet.Rows("JOINT RESTRAINT ASSIGNMENTS").Select(r => r.GetValueOrDefault("Joint") ?? "").ToHashSet(StringComparer.Ordinal);
        var joints = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = template.Rows("CONNECTIVITY - FRAME").Concat(template.Rows("CONNECTIVITY - AREA")).Concat(template.Rows("CONNECTIVITY - SOLID")).SelectMany(r => r.Where(c => c.Key.StartsWith("Joint", StringComparison.Ordinal)).Select(c => c.Value)).ToHashSet(StringComparer.Ordinal);
        var added = 0;
        foreach (var (name, p) in template.Joints)
        {
            if (!used.Contains(name)) continue;
            var (x, y, z) = place((p[0], p[1], p[2]));
            double[] at = [Math.Round(x, 9), Math.Round(y, 9), Math.Round(z, 9)];
            if (!there.TryGetValue(Cell(at, tol), out var j)) { there[Cell(at, tol)] = j = sheet.Joint(at); added++; }
            joints[name] = j;
        }
        var objects = new Dictionary<string, Dictionary<string, string>> { ["Frame"] = new(StringComparer.Ordinal), ["Area"] = new(StringComparer.Ordinal), ["Solid"] = new(StringComparer.Ordinal) };
        foreach (var (key, table) in new[] { ("Frame", "CONNECTIVITY - FRAME"), ("Area", "CONNECTIVITY - AREA"), ("Solid", "CONNECTIVITY - SOLID") })
            foreach (var r in template.Rows(table)) objects[key][r[key]] = sheet.Next(key.ToLowerInvariant(), table, key);
        // A template with sections of its own (the pipe, Underground Concrete) brings them and their material when the model has none
        // of that name, as SAP2000 brings an underground wall's WALL and 4000Psi (S9ug, 2026-12-23). One the model has with another
        // thickness stays as it is, and the template's goes beside it under the next free name.
        var ground = f.Kind.Equals(SapUnderground.Kind, StringComparison.OrdinalIgnoreCase);
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        var brought = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in template.Rows("AREA SECTION PROPERTIES").Where(r => (ground || f.Kind.Equals(SapPipesPlates.Kind, StringComparison.OrdinalIgnoreCase)) && template.Rows("AREA SECTION ASSIGNMENTS").Exists(a => a.GetValueOrDefault("Section") == r.GetValueOrDefault("Section"))))
        {
            static double Thick(Dictionary<string, string> r) => double.TryParse(r.GetValueOrDefault("Thickness"), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            var name = section["Section"];
            if (sheet.Rows("AREA SECTION PROPERTIES").Find(r => r.GetValueOrDefault("Section") == name) is { } has)
            {
                if (Math.Abs(Thick(has) - Thick(section)) < 1e-6 * Math.Max(1, Thick(section))) continue;
                var k = 1; while (m.ShellSections.Exists(x => x.Name == $"{name}-{k}")) k++;
                renamed[name] = $"{name}-{k}";
            }
            var material = section.GetValueOrDefault("Material") ?? "";
            var bring = !m.Materials.Exists(x => x.Name == material) && brought.Add(material);
            foreach (var (table, rows) in template.Have.Where(t => t.Key.StartsWith("AREA SECTION PROPERT", StringComparison.Ordinal) || bring && t.Key.StartsWith("MATERIAL PROPERTIES", StringComparison.Ordinal)))
                foreach (var r in rows)
                    if (table.StartsWith("AREA", StringComparison.Ordinal) ? r.GetValueOrDefault("Section") == section["Section"] : r.GetValueOrDefault("Material") == material)
                        sheet.Add(table, [.. r.Select(c => (c.Key, c.Key == "Section" ? renamed.GetValueOrDefault(c.Value, c.Value) : c.Value))]);
        }
        // Underground Concrete's load patterns, their cases, its joint patterns and COMB1 under SAP2000's own names (S9ug). Those the
        // model has are used as they are, a COMB1 it has gets the next number. SAP2000's save has SELF where the new model had DEAD:
        // here a pattern of the model is never taken away, so DEAD stays beside it.
        if (ground)
        {
            foreach (var (table, key) in new[] { ("LOAD PATTERN DEFINITIONS", "LoadPat"), ("LOAD CASE DEFINITIONS", "Case"), ("JOINT PATTERN DEFINITIONS", "Pattern"), ("CASE - STATIC 1 - LOAD ASSIGNMENTS", "Case") })
            {
                var have = sheet.Rows(table.StartsWith("CASE -", StringComparison.Ordinal) ? "LOAD CASE DEFINITIONS" : table).Select(r => r.GetValueOrDefault(key) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var r in template.Rows(table)) if (!have.Contains(r.GetValueOrDefault(key) ?? "") && r.GetValueOrDefault(key) != "MODAL") sheet.Add(table, [.. r.Select(c => (c.Key, c.Value))]);
            }
            var combos = sheet.Rows("COMBINATION DEFINITIONS").Select(r => r.GetValueOrDefault("ComboName") ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
            var k = 1; while (combos.Contains("COMB" + k.ToString(CultureInfo.InvariantCulture))) k++;
            foreach (var r in template.Rows("COMBINATION DEFINITIONS")) sheet.Add("COMBINATION DEFINITIONS", [.. r.Select(c => (c.Key, c.Key == "ComboName" ? "COMB" + k.ToString(CultureInfo.InvariantCulture) : c.Value))]);
        }
        foreach (var (table, rows) in template.Have)
        {
            var key = rows.Count == 0 || table == "JOINT COORDINATES" ? null : rows[0].Keys.First();
            if (key == "Joint")
            {
                foreach (var r in rows)
                    if (joints.TryGetValue(r["Joint"], out var j) && (table != "JOINT RESTRAINT ASSIGNMENTS" || held.Add(j) || ground && sheet.Freed.Add(j)))
                        sheet.Add(table, [.. r.Select(c => (c.Key, c.Key == "Joint" ? j : c.Value))]);
            }
            else if (key is "Frame" or "Area" or "Solid")
                foreach (var r in rows)
                    if (objects[key].TryGetValue(r[key], out var name))
                        sheet.Add(table, [.. r.Where(c => !(table.StartsWith("CONNECTIVITY", StringComparison.Ordinal) && c.Key is "Length" or "CentroidX" or "CentroidY" or "CentroidZ" or "GUID"))
                            .Select(c => (c.Key, c.Key == key ? name : table.StartsWith("CONNECTIVITY", StringComparison.Ordinal) && c.Key.StartsWith("Joint", StringComparison.Ordinal) ? joints[c.Value] : table == "AREA SECTION ASSIGNMENTS" && c.Key == "Section" ? renamed.GetValueOrDefault(c.Value, c.Value) : c.Value))]);
        }
        var now = SapFoundations.Read(m, sheet.Text(written));
        var system = "";
        var grid = template.Rows("GRID LINES").Where(r => r.GetValueOrDefault("AxisDir") is "X" or "Y" or "Z" or "R" or "T").Select(r => (r["AxisDir"], r.GetValueOrDefault("GridID") ?? "", double.TryParse(r.GetValueOrDefault(r["AxisDir"] == "T" ? "TAngle" : "XRYZCoord"), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0)).ToList();
        // The pipe brings no grid lines and no coordinate system to a model (SF1-pipe, 2026-12-23).
        if (f.Gridlines && !f.Kind.Equals(SapPipesPlates.Kind, StringComparison.OrdinalIgnoreCase) && grid.Exists(l => l.Item1 != "Z"))
        {
            var names = sheet.Rows("COORDINATE SYSTEMS").Select(r => r.GetValueOrDefault("Name") ?? "").Concat((m.DefinitionTables?.GetValueOrDefault("Coordinate Systems") ?? []).Select(r => r.GetValueOrDefault("Name") ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var k = 1; while (names.Contains("CSYS" + k.ToString(CultureInfo.InvariantCulture))) k++;
            system = "CSYS" + k.ToString(CultureInfo.InvariantCulture);
            // The model's kept systems go along (Take keeps the tables of the model read back over them).
            foreach (var t in new[] { "Coordinate Systems", "Grid Lines" })
                if (m.DefinitionTables?.GetValueOrDefault(t) is { } was) (now.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[t] = [.. was];
            System(now, system, origin, grid);
        }
        return (now, added, objects["Frame"].Count, objects["Area"].Count + objects["Solid"].Count, system);
    }

    // ---- 2D Trusses (in the X-Z plane) ----
    // Read from SAP2000 26.3's own export of each default model (Ahmed's PC, 2026-12-04): every truss is centred on
    // the origin, the chords have no releases, the diagonals and verticals are released T and M3 at the start and M3
    // at the end, the left support is a pin (U1 U2 U3 R1 R3) and the right one a roller (U2 U3 R1 R3).

    private const string Pin2D = "UX UY UZ RX RZ", Roller2D = "UY UZ RX RZ";

    private static void Truss2D(Geo g, Form f, string type, string chords, string braces)
    {
        if (type == "Pratt Truss")
        {
            // SAP2000's form: L1 5 with N1 4 divisions to the left of the origin, L2 8 with N2 6 to its right; the top
            // chord straight from H1 1 at the left end up to H2 4 over the origin and down to H3 2 at the right end;
            // the bottom chord level at z 0; a vertical at every node; each diagonal from the bottom of a node up to
            // the top of the next node toward the origin.
            double l1 = f.Len("l1", 5), l2 = f.Len("l2", 8), h1 = f.Len("h1", 1), h2 = f.Len("h2", 4), h3 = f.Len("h3", 2);
            int n1 = f.Count("n1", 4), n2 = f.Count("n2", 6);
            var xs = new List<double>(); var hs = new List<double>();
            for (var k = 0; k <= n1; k++) { xs.Add(-l1 + l1 * k / n1); hs.Add(h1 + (h2 - h1) * k / n1); }
            for (var k = 1; k <= n2; k++) { xs.Add(l2 * k / n2); hs.Add(h2 + (h3 - h2) * k / n2); }
            var bot = xs.Select(x => g.J(x, 0, 0)).ToList();
            var top = xs.Select((x, k) => g.J(x, 0, hs[k])).ToList();
            for (var k = 0; k + 1 < xs.Count; k++) g.F(bot[k], bot[k + 1], chords);
            for (var k = 0; k + 1 < xs.Count; k++) g.F(top[k], top[k + 1], chords);
            // The verticals carry no releases, only the diagonals do (SAP2000 26.3's export, 2026-12-04).
            for (var k = 0; k < xs.Count; k++) g.F(bot[k], top[k], braces);
            for (var k = 0; k + 1 < xs.Count; k++)
                if (k < n1) g.F(bot[k], top[k + 1], braces, Rel.Truss2D); else g.F(bot[k + 1], top[k], braces, Rel.Truss2D);
            g.Hold(bot[0], Pin2D); g.Hold(bot[^1], Roller2D);
            g.GridX(xs);
            return;
        }
        int n = f.Count("divisions", 3);
        double len = f.Len("division_length", 3), h = f.Len("height", 3), x0 = -n * len / 2;
        var b = Enumerable.Range(0, n + 1).Select(k => g.J(x0 + k * len, 0, 0)).ToList();
        for (var k = 0; k < n; k++) g.F(b[k], b[k + 1], chords);
        if (type == "Sloped Truss")
        {
            // A Warren truss: the top chord's nodes over the middle of each division at the height, no verticals;
            // grid lines at every half division.
            var t = Enumerable.Range(0, n).Select(k => g.J(x0 + (k + 0.5) * len, 0, h)).ToList();
            for (var k = 0; k + 1 < n; k++) g.F(t[k], t[k + 1], chords);
            for (var k = 0; k < n; k++) g.F(b[k], t[k], braces, Rel.Truss2D);
            for (var k = 0; k < n; k++) g.F(b[k + 1], t[k], braces, Rel.Truss2D);
            g.Hold(b[0], Pin2D); g.Hold(b[^1], Roller2D);
            g.GridX(Enumerable.Range(0, 2 * n + 1).Select(k => x0 + k * len / 2));
            return;
        }
        // Vertical Truss: both chords level, a vertical at every node (the ends too, not released), X bracing in every
        // division (the two diagonals cross without a joint).
        var u = Enumerable.Range(0, n + 1).Select(k => g.J(x0 + k * len, 0, h)).ToList();
        for (var k = 0; k < n; k++) g.F(u[k], u[k + 1], chords);
        for (var k = 0; k <= n; k++) g.F(b[k], u[k], braces); // the verticals have no releases (SAP2000's export)
        for (var k = 0; k < n; k++) { g.F(b[k], u[k + 1], braces, Rel.Truss2D); g.F(b[k + 1], u[k], braces, Rel.Truss2D); }
        g.Hold(b[0], Pin2D); g.Hold(b[^1], Roller2D);
        g.GridX(Enumerable.Range(0, n + 1).Select(k => x0 + k * len));
    }

    // ---- 3D Trusses ----
    // Read from SAP2000 26.3's own export of each default model (2026-12-04). The braces are released T, M2 and M3 at
    // the start and M2 and M3 at the end; chords and legs have no releases; the supports are pins (U1 U2 U3).

    /// <summary>The default Elevation / Width / a[H] / b[W] rows of SAP2000's Transmission Tower 1 to 4 forms, as its
    /// default models export them.</summary>
    public static readonly Dictionary<string, (double Elevation, double Width, double A, double B)[]> TowerRows = new()
    {
        ["Transmission Tower 1"] = [(0, 10, 0, 0), (4, 8, 0.3, 0.3), (8, 6, 0.3, 0.3), (12, 4, 0.3, 0.3), (16, 2, 0.3, 1), (18, 2, 0, 1), (20, 2, 0, 1), (22, 2, 0, 1)],
        ["Transmission Tower 2"] = [(0, 10, 0, 0), (5, 8, 0, 1), (10, 6, 0, 1), (15, 4, 0, 1), (20, 2, 0, 1)],
        ["Transmission Tower 3"] = [(0, 4, 0, 0), (5, 4, 0, 0.5), (10, 4, 0, 0.5), (15, 4, 0, 0.5), (20, 4, 0, 0.5)],
        ["Transmission Tower 4"] = [(0, 4, 0.3, 0), (5, 4, 0.3, 0.5), (10, 4, 0.3, 0.5), (15, 4, 0.3, 0.5), (20, 4, 0.3, 0.5)],
    };

    private static void Truss3D(Geo g, Form f, string type, string chords, string braces)
    {
        if (type == "Roof Truss")
        {
            // Bays 3 x 3 of span 9, 6 divisions each, height 1.5, centred: the bottom layer on every division line at
            // z 0, the top layer at the height over the middle of each bottom cell and one ring of cells beyond the
            // edge; each bottom joint braced up to the four top joints round it; pinned at the bays' corners.
            int bx = f.Count("bays_x", 3), by = f.Count("bays_y", 3), dx = f.Count("divisions_x", 6), dy = f.Count("divisions_y", 6);
            double lx = f.Len("span_x", 9), ly = f.Len("span_y", 9), h = f.Len("height", 1.5);
            int nx = bx * dx, ny = by * dy; double sx = lx / dx, sy = ly / dy, ox = -bx * lx / 2, oy = -by * ly / 2;
            var bot = new int[nx + 1, ny + 1];
            for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++) bot[i, j] = g.J(ox + i * sx, oy + j * sy, 0);
            var top = new int[nx + 2, ny + 2];
            for (var i = 0; i <= nx + 1; i++) for (var j = 0; j <= ny + 1; j++) top[i, j] = g.J(ox + (i - 0.5) * sx, oy + (j - 0.5) * sy, h);
            for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++)
            {
                if (j < ny) g.F(bot[i, j], bot[i, j + 1], chords);
                if (i < nx) g.F(bot[i, j], bot[i + 1, j], chords);
            }
            for (var i = 0; i <= nx + 1; i++) for (var j = 0; j <= ny + 1; j++)
            {
                if (j <= ny) g.F(top[i, j], top[i, j + 1], chords);
                if (i <= nx) g.F(top[i, j], top[i + 1, j], chords);
            }
            for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++)
                foreach (var t in new[] { top[i, j], top[i, j + 1], top[i + 1, j], top[i + 1, j + 1] }) g.F(bot[i, j], t, braces, Rel.Truss3D);
            for (var i = 0; i <= bx; i++) for (var j = 0; j <= by; j++) g.Pin(bot[i * dx, j * dy]);
            g.GridX(Enumerable.Range(0, nx + 1).Select(i => ox + i * sx)); g.GridY(Enumerable.Range(0, ny + 1).Select(j => oy + j * sy));
            return;
        }
        // Transmission Towers 1 to 4: one rule, the rows giving each level's elevation, width, a and b. Towers 1 to 3
        // are square, Tower 4 a triangle (width = its side), centred on the origin. A leg runs from each corner of a
        // level to the same corner of the next (one frame); in each panel a brace runs from each leg at a of the
        // panel's height up to each of the two sides beside that corner of the level above, b of the width along it
        // (b 1 reaches the next corner). Each level above the base has its ring of sides and, between each
        // corner's two b points, a plan brace. Pinned at the base corners.
        var defaults = TowerRows[type];
        var rows = f.Profile.Count > 0
            ? f.Profile.Select((p, k) => (p.Elevation, Width: p.Size, A: k < f.Fractions.Count ? f.Fractions[k].A : 0, B: k < f.Fractions.Count ? f.Fractions[k].B : 1)).ToList()
            : defaults.ToList();
        if (rows.Count < 2) throw new ArgumentException("A tower needs two Elevation/Width rows or more.");
        for (var r = 0; r < rows.Count; r++)
        {
            if (!(rows[r].Width > 0)) throw new ArgumentException("Each width must be above 0.");
            if (r > 0 && !(rows[r].Elevation > rows[r - 1].Elevation + 1e-9)) throw new ArgumentException("The elevations rise from row to row.");
            if (r > 0 && !(rows[r].A >= 0 && rows[r].A < 1)) throw new ArgumentException("a[H] is 0 or more and below 1.");
            if (r > 0 && !(rows[r].B >= 0 && rows[r].B <= 1)) throw new ArgumentException("b[W] is 0 to 1.");
        }
        var sides = type == "Transmission Tower 4" ? 3 : 4;
        (double X, double Y)[] Corners(double w) => sides == 4
            ? [(-w / 2, -w / 2), (-w / 2, w / 2), (w / 2, -w / 2), (w / 2, w / 2)]
            : [(-w / 2, -w / (2 * Math.Sqrt(3))), (w / 2, -w / (2 * Math.Sqrt(3))), (0, w / Math.Sqrt(3))];
        // Each corner's two neighbours along the sides, in the order SAP2000 lists the braces.
        int[][] next = sides == 4 ? [[1, 2], [0, 3], [3, 0], [2, 1]] : [[1, 2], [0, 2], [1, 0]];
        int[][] cutFrom = sides == 4 ? next : [[1, 2], [0, 2], [0, 1]];
        int[][] ring = sides == 4 ? [[0, 2], [1, 3], [0, 1], [2, 3]] : [[0, 1], [0, 2], [2, 1]];
        var low = Corners(rows[0].Width);
        foreach (var c in low) g.Pin(g.J(c.X, c.Y, rows[0].Elevation));
        var plan = new List<int[]>();
        for (var r = 1; r < rows.Count; r++)
        {
            var up = Corners(rows[r].Width);
            double z0 = rows[r - 1].Elevation, z1 = rows[r].Elevation, a = rows[r].A, bw = rows[r].B;
            int Along(int c, int d) => g.J(up[c].X + (up[d].X - up[c].X) * bw, up[c].Y + (up[d].Y - up[c].Y) * bw, z1);
            var cut = new List<int>();
            for (var c = 0; c < sides; c++)
            {
                g.F(g.J(low[c].X, low[c].Y, z0), g.J(up[c].X, up[c].Y, z1), chords);
                var foot = g.J(low[c].X + (up[c].X - low[c].X) * a, low[c].Y + (up[c].Y - low[c].Y) * a, z0 + (z1 - z0) * a);
                foreach (var d in next[c]) g.F(foot, Along(c, d), braces, Rel.Truss3D);
            }
            for (var c = 0; c < sides; c++) plan.Add([Along(c, cutFrom[c][0]), Along(c, cutFrom[c][1])]);
            low = up;
        }
        // Then each level's ring, then its plan braces, as SAP2000 lists them.
        for (var r = 1; r < rows.Count; r++)
        {
            var up = Corners(rows[r].Width); var z = rows[r].Elevation;
            foreach (var s in ring) g.F(g.J(up[s[0]].X, up[s[0]].Y, z), g.J(up[s[1]].X, up[s[1]].Y, z), chords);
        }
        foreach (var p in plan) g.F(p[0], p[1], braces, Rel.Truss3D);
        g.Levels.AddRange(rows.Select(r => r.Elevation));
        if (sides == 4) { var xs = rows.SelectMany(r => new[] { -r.Width / 2, r.Width / 2 }).ToList(); g.GridX(xs); g.GridY(xs); }
    }

    // ---- 2D Frames (in the X-Z plane) ----

    private static void Frame2D(Geo g, Form f, string type, string beams, string columns, string braces)
    {
        // SAP2000 26.3's own models (exported on Ahmed's PC, 2026-12-04): centred on the origin, a 2D pin (U1 U2 U3 R1 R3)
        // under every column, beams whole from column to column, no releases anywhere. Portal: 2 stories, 2 bays. The
        // braced frames: 2 stories, 3 bays, braces in every second bay (the 2nd, 4th, ...). Concentric: an X of two whole
        // braces in each story. Eccentric: a chevron from the bay's bottom corners to the beam above, either side of the
        // gap; the beam stays whole and SAP2000 meshes it at those points (its frames auto-mesh at joints).
        bool portal = type == "Portal", eccentric = type == "Braced (Eccentric)";
        int stories = f.Count("stories", 2), bays = f.Count("bays", portal ? 2 : 3);
        double h = f.Len("story_height", 3), w = f.Len("bay_width", 6), gap = f.N("gap_width", 1);
        if (eccentric && !(gap >= 0 && gap < w)) throw new ArgumentException("The gap width is 0 or more and less than the bay width.");
        double x0 = -bays * w / 2;
        var at = new int[bays + 1, stories + 1];
        for (var i = 0; i <= bays; i++) for (var s = 0; s <= stories; s++) at[i, s] = g.J(x0 + i * w, 0, s * h);
        for (var s = 1; s <= stories; s++)
        {
            for (var i = 0; i <= bays; i++) g.F(at[i, s - 1], at[i, s], columns);
            for (var i = 0; i < bays; i++)
            {
                g.F(at[i, s], at[i + 1, s], beams);
                if (portal || i % 2 == 0) continue;
                if (!eccentric) { g.F(at[i, s - 1], at[i + 1, s], braces); g.F(at[i, s], at[i + 1, s - 1], braces); continue; }
                double mid = x0 + (i + 0.5) * w;
                g.F(at[i, s - 1], g.J(mid - gap / 2, 0, s * h), braces);
                g.F(g.J(mid + gap / 2, 0, s * h), at[i + 1, s - 1], braces);
            }
        }
        for (var i = 0; i <= bays; i++) g.Hold(at[i, 0], Pin2D);
        g.GridX(Enumerable.Range(0, bays + 1).Select(i => x0 + i * w));
        g.Levels.AddRange(Enumerable.Range(0, stories + 1).Select(s => s * h));
    }

    // ---- 3D Frames ----

    private static void Frame3D(Geo g, Form f, string type, string beams, string columns, string areas)
    {
        // As SAP2000 26.3 makes them (exported on Ahmed's PC, 2026-12-04): centred on the origin, pinned (U1 U2 U3) under
        // every column, beams whole from column to column. Open Frame: 2 stories, 3 x 2 bays of 6 m; the others 10 stories,
        // 5 x 3 bays of 6 m, the slab types with 4 x 4 divisions.
        bool open = type == "Open Frame Building";
        int stories = f.Count("stories", open ? 2 : 10), bx = f.Count("bays_x", open ? 3 : 5), by = f.Count("bays_y", open ? 2 : 3);
        double h = f.Len("story_height", 3), wx = f.Len("bay_width_x", 6), wy = f.Len("bay_width_y", 6);
        double ox = -bx * wx / 2, oy = -by * wy / 2;
        bool slabs = areas.Length > 0;
        int dx = slabs ? f.Count("divisions_x", 4) : 1, dy = slabs ? f.Count("divisions_y", 4) : 1;
        bool perimeter = type == "Perimeter Frame Building";
        bool Edge(int i, int j) => i == 0 || j == 0 || i == bx || j == by;
        for (var s = 1; s <= stories; s++)
        {
            double z0 = (s - 1) * h, z = s * h;
            for (var i = 0; i <= bx; i++) for (var j = 0; j <= by; j++)
                if (!perimeter || Edge(i, j)) g.F(g.J(ox + i * wx, oy + j * wy, z0), g.J(ox + i * wx, oy + j * wy, z), columns);
            if (beams.Length > 0)
            {
                // Beams on every grid line (perimeter: the outer ones), whole from column to column.
                for (var j = 0; j <= by; j++) if (!perimeter || j == 0 || j == by)
                    for (var i = 0; i < bx; i++) g.F(g.J(ox + i * wx, oy + j * wy, z), g.J(ox + (i + 1) * wx, oy + j * wy, z), beams);
                for (var i = 0; i <= bx; i++) if (!perimeter || i == 0 || i == bx)
                    for (var j = 0; j < by; j++) g.F(g.J(ox + i * wx, oy + j * wy, z), g.J(ox + i * wx, oy + (j + 1) * wy, z), beams);
            }
            // One slab per bay, auto meshed into the form's divisions (SAP2000's Area Auto Mesh, Number of Elements).
            if (slabs)
                for (var i = 0; i < bx; i++) for (var j = 0; j < by; j++)
                    g.A([g.J(ox + i * wx, oy + j * wy, z), g.J(ox + (i + 1) * wx, oy + j * wy, z), g.J(ox + (i + 1) * wx, oy + (j + 1) * wy, z), g.J(ox + i * wx, oy + (j + 1) * wy, z)], areas, (dx, dy));
        }
        for (var i = 0; i <= bx; i++) for (var j = 0; j <= by; j++) if (!perimeter || Edge(i, j)) g.Pin(g.J(ox + i * wx, oy + j * wy, 0));
        g.GridX(Enumerable.Range(0, bx + 1).Select(i => ox + i * wx)); g.GridY(Enumerable.Range(0, by + 1).Select(j => oy + j * wy));
        g.Levels.AddRange(Enumerable.Range(0, stories + 1).Select(s => s * h));
    }

    // ---- Wall (X-Z plane) and Flat Slab (X-Y plane) ----

    private static void Wall(Geo g, Form f, string areas)
    {
        // SAP2000 26.3's "Shear Wall" (exported on Ahmed's PC, 2026-12-04): 6 x 6 divisions of 1 m, centred on the origin
        // along X, fixed at every base joint.
        int nx = f.Count("divisions_x", 6), nz = f.Count("divisions_z", 6);
        double wx = f.Len("width_x", 1), wz = f.Len("width_z", 1), x0 = -nx * wx / 2;
        for (var i = 0; i < nx; i++) for (var k = 0; k < nz; k++)
            g.A([g.J(x0 + i * wx, 0, k * wz), g.J(x0 + (i + 1) * wx, 0, k * wz), g.J(x0 + (i + 1) * wx, 0, (k + 1) * wz), g.J(x0 + i * wx, 0, (k + 1) * wz)], areas);
        for (var i = 0; i <= nx; i++) g.Fix(g.J(x0 + i * wx, 0, 0));
        g.GridX(Enumerable.Range(0, nx + 1).Select(i => x0 + i * wx));
        g.Levels.AddRange(Enumerable.Range(0, nz + 1).Select(k => k * wz));
    }

    private static void FlatSlab(Geo g, Form f, string areas)
    {
        // SAP2000 26.3's "Slab" (exported on Ahmed's PC, 2026-12-04): 3 x 3 divisions of 8 m with a 4 m middle strip,
        // centred on the origin. Each division is a column strip, the middle strip and a column strip, and each strip is
        // meshed in two; pinned (U1 U2 U3) at the column lines' crossings.
        int nx = f.Count("divisions_x", 3), ny = f.Count("divisions_y", 3);
        double wx = f.Len("width_x", 8), wy = f.Len("width_y", 8), mx = f.N("middle_strip_x", 4), my = f.N("middle_strip_y", 4);
        if (!(mx >= 0 && mx < wx) || !(my >= 0 && my < wy)) throw new ArgumentException("A middle strip is 0 or more and narrower than its division.");
        double ox = -nx * wx / 2, oy = -ny * wy / 2;
        static List<double> Lines(int n, double w, double mid, double o)
        {
            var cuts = mid > 1e-9 ? new[] { 0, (w - mid) / 2, (w + mid) / 2 } : new[] { 0.0 };
            var ends = cuts.Skip(1).Append(w).ToArray();
            var at = new List<double>();
            for (var i = 0; i < n; i++)
                for (var k = 0; k < cuts.Length; k++) { at.Add(o + i * w + cuts[k]); at.Add(o + i * w + (cuts[k] + ends[k]) / 2); }
            at.Add(o + n * w);
            return at;
        }
        var xs = Lines(nx, wx, mx, ox); var ys = Lines(ny, wy, my, oy);
        for (var i = 0; i + 1 < xs.Count; i++) for (var j = 0; j + 1 < ys.Count; j++)
            g.A([g.J(xs[i], ys[j], 0), g.J(xs[i + 1], ys[j], 0), g.J(xs[i + 1], ys[j + 1], 0), g.J(xs[i], ys[j + 1], 0)], areas);
        for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++) g.Pin(g.J(ox + i * wx, oy + j * wy, 0));
        g.GridX(Enumerable.Range(0, nx + 1).Select(i => ox + i * wx)); g.GridY(Enumerable.Range(0, ny + 1).Select(j => oy + j * wy));
    }

    // ---- Shells ----

    private static void Shells(Geo g, Form f, string type, string areas, string columns)
    {
        // Every default and shape below is SAP2000 26.3's own (its .s2k exports on Ahmed's PC, 2026-12-04).
        const double D = Math.PI / 180;
        switch (type)
        {
            case "Cylinder":
            {
                double h = f.Len("height", 4), r = f.Len("radius", 2); int nz = f.Count("divisions_z", 4), na = f.Count("divisions_angular", 16, 3);
                Revolve(g, Enumerable.Range(0, nz + 1).Select(k => (r, h * k / nz)).ToList(), 0, 360, na, areas);
                break;
            }
            case "Barrel Shell":
            case "Multi-Bay Cylindrical Shell":
            {
                // The barrel runs along X, centred on the origin; its arc, in the Y-Z plane, rolls down the angle T from
                // the crown each side to its edges at z 0; more bays sit side by side along Y, centred too. One barrel:
                // its end arcs held in Y and Z, the edges' two corners at one end also in X. More bays: each bay's edge
                // corners pinned at both ends.
                double l = f.Len("length", 8), t = f.Len("roll_down_angle", 90), r = f.Len("radius", 1);
                int nl = f.Count("divisions_axial", 8), na = f.Count("divisions_angular", 8), bays = type == "Barrel Shell" ? 1 : f.Count("bays_y", 3);
                if (t > 90) throw new ArgumentException("The roll down angle is 90 or less.");
                double half = r * Math.Sin(t * D), rise = r * Math.Cos(t * D), x0 = -l / 2;
                for (var b = 0; b < bays; b++)
                {
                    double cy = -bays * half + half + b * 2 * half;
                    var arc = Enumerable.Range(0, na + 1).Select(k => { var a = (-t + 2 * t * k / na) * D; return (Y: cy + r * Math.Sin(a), Z: r * Math.Cos(a) - rise); }).ToList();
                    for (var i = 0; i < nl; i++) for (var k = 0; k < na; k++)
                        g.A([g.J(x0 + l * i / nl, arc[k].Y, arc[k].Z), g.J(x0 + l * (i + 1) / nl, arc[k].Y, arc[k].Z), g.J(x0 + l * (i + 1) / nl, arc[k + 1].Y, arc[k + 1].Z), g.J(x0 + l * i / nl, arc[k + 1].Y, arc[k + 1].Z)], areas);
                    if (bays == 1)
                    {
                        foreach (var x in new[] { x0, -x0 }) foreach (var (y, z) in arc) g.Hold(g.J(x, y, z), "UY UZ");
                        g.Hold(g.J(x0, arc[0].Y, arc[0].Z), "UX UY UZ"); g.Hold(g.J(x0, arc[^1].Y, arc[^1].Z), "UX UY UZ");
                    }
                    else
                        foreach (var x in new[] { x0, -x0 }) { g.Pin(g.J(x, arc[0].Y, arc[0].Z)); g.Pin(g.J(x, arc[^1].Y, arc[^1].Z)); }
                }
                break;
            }
            case "Hyperbolic Paraboloid":
            {
                // Four bilinear patches about the origin, 8 x 8 shells each: z = H1 at the four outer corners, H1 + H2
                // along the two centre lines, z = H1 + H2 (u + v - u v) with u, v rising from 0 at the outer edges to 1 on
                // the centre lines. A column from z 0 up to each outer corner, pinned at its foot.
                double lx = f.Len("span_x", 20), ly = f.Len("span_y", 20), h1 = f.Len("h1", 10), h2 = f.Len("h2", 15);
                int nx = f.Count("divisions_x", 8), ny = f.Count("divisions_y", 8);
                double a = lx / 2, bh = ly / 2;
                double Z(double x, double y) { double u = 1 - Math.Abs(x) / a, v = 1 - Math.Abs(y) / bh; return h1 + h2 * (u + v - u * v); }
                double X(int i) => -a + lx * i / (2.0 * nx);
                double Y(int j) => -bh + ly * j / (2.0 * ny);
                for (var i = 0; i < 2 * nx; i++) for (var j = 0; j < 2 * ny; j++)
                    g.A([g.J(X(i), Y(j), Z(X(i), Y(j))), g.J(X(i + 1), Y(j), Z(X(i + 1), Y(j))), g.J(X(i + 1), Y(j + 1), Z(X(i + 1), Y(j + 1))), g.J(X(i), Y(j + 1), Z(X(i), Y(j + 1)))], areas);
                foreach (var (x, y) in new[] { (-a, -bh), (a, -bh), (a, bh), (-a, bh) })
                {
                    var foot = g.J(x, y, 0);
                    g.F(foot, g.J(x, y, Z(x, y)), columns);
                    g.Pin(foot);
                }
                g.GridX([-a, a]); g.GridY([-bh, bh]);
                break;
            }
            case "Partial Sphere":
            {
                // Ty from the Z axis (0 at the top), Tz from X counter-clockwise; the centre at the origin.
                double ty1 = f.N("ty1", 30), ty2 = f.N("ty2", 135), tz1 = f.N("tz1", 0), tz2 = f.N("tz2", 270), r = f.Len("radius", 20);
                int na = f.Count("divisions_angular", 30), nz = f.Count("divisions_z", 10);
                if (!(ty1 >= 0 && ty2 > ty1 && ty2 <= 180)) throw new ArgumentException("The start and end angles from Z are 0 to 180, the end above the start.");
                if (!(tz2 > tz1 && tz2 - tz1 <= 360)) throw new ArgumentException("The end angle from X is above the start, by 360 or less.");
                var profile = Enumerable.Range(0, nz + 1).Select(k => { var a = (ty1 + (ty2 - ty1) * k / nz) * D; return (r * Math.Sin(a), r * Math.Cos(a)); }).Reverse().ToList();
                Revolve(g, profile, tz1, tz2, na, areas);
                break;
            }
            case "Spherical Dome":
            {
                // The crown on the Z axis; the dome rolls down T from the crown to its edge at z 0.
                double r = f.Len("radius", 10), t = f.Len("roll_down_angle", 90); int na = f.Count("divisions_angular", 16, 3), nz = f.Count("divisions_z", 8);
                if (t > 180) throw new ArgumentException("The roll down angle is 180 or less.");
                var drop = r * Math.Cos(t * D);
                Revolve(g, Enumerable.Range(0, nz + 1).Select(k => { var a = t * D * (nz - k) / nz; return (r * Math.Sin(a), r * Math.Cos(a) - drop); }).ToList(), 0, 360, na, areas);
                break;
            }
            case "Parabolic Dome":
            {
                // The curve C.z = x² turned about Z between Start X and End X, so the dome stands with its edge at
                // End X on z 0 and rises toward the axis.
                double x1 = f.N("start_x", 5), x2 = f.Len("end_x", 20), tz1 = f.N("tz1", 0), tz2 = f.N("tz2", 360), c = f.Len("c", 30);
                int na = f.Count("divisions_angular", 15, 3), nz = f.Count("divisions_z", 10);
                if (!(x1 >= 0 && x1 < x2)) throw new ArgumentException("Start X is 0 or more and below End X.");
                if (!(tz2 > tz1 && tz2 - tz1 <= 360)) throw new ArgumentException("The end angle is above the start, by 360 or less.");
                Revolve(g, Enumerable.Range(0, nz + 1).Select(k => { var x = x2 - (x2 - x1) * k / nz; return (x, (x2 * x2 - x * x) / c); }).ToList(), tz1, tz2, na, areas);
                break;
            }
        }
    }

    /// <summary>Shells of a surface turned about Z: the profile (radius, z) from its supported end (pinned) onward,
    /// swept from angle a1 to a2 in n steps. A profile point on the axis makes triangles there.</summary>
    private static void Revolve(Geo g, List<(double R, double Z)> profile, double a1, double a2, int n, string areas)
    {
        var full = Math.Abs(a2 - a1 - 360) < 1e-9;
        int Pt(int k, int s)
        {
            var (r, z) = profile[k];
            if (r < 1e-9) return g.J(0, 0, z);
            var a = (a1 + (a2 - a1) * (full ? s % n : s) / n) * Math.PI / 180;
            return g.J(r * Math.Cos(a), r * Math.Sin(a), z);
        }
        for (var k = 0; k + 1 < profile.Count; k++)
            for (var s = 0; s < n; s++)
                g.A([Pt(k, s), Pt(k, s + 1), Pt(k + 1, s + 1), Pt(k + 1, s)], areas);
        for (var s = 0; s <= (full ? n - 1 : n); s++) g.Pin(Pt(0, s));
        g.Levels.AddRange(profile.Select(p => p.Z));
    }

    // ---- Staircases ----

    private static void Stairs(Geo g, Form f, string type, string areas)
    {
        // Every default and shape below is SAP2000 26.3's own (its forms and .s2k exports on Ahmed's PC, 2026-12-04).
        if (type == "Spiral Staircase")
        {
            // A helicoid: from T1 to T2 about Z, between the inner and outer radius, rising the total height; pinned
            // along its first and last radial edges.
            double t1 = f.N("t1", 45), t2 = f.N("t2", 765), ri = f.N("inner_radius", 3), ro = f.Len("outer_radius", 6), rise = f.N("total_height", 12);
            int na = f.Count("divisions_angular", 72), nr = f.Count("divisions_radial", 4);
            if (!(t2 > t1)) throw new ArgumentException("The end angle T2 is above the start angle T1.");
            if (!(ri >= 0 && ri < ro)) throw new ArgumentException("The inner radius is 0 or more and below the outer radius.");
            if (Math.Abs(rise) < 1e-9) throw new ArgumentException("The total height is not 0.");
            int Pt(int a, int r)
            {
                var ang = (t1 + (t2 - t1) * a / na) * Math.PI / 180; var rad = ri + (ro - ri) * r / nr;
                return g.J(rad * Math.Cos(ang), rad * Math.Sin(ang), rise * a / na);
            }
            for (var a = 0; a < na; a++) for (var r = 0; r < nr; r++) g.A([Pt(a, r), Pt(a, r + 1), Pt(a + 1, r + 1), Pt(a + 1, r)], areas);
            for (var r = 0; r <= nr; r++) { g.Pin(Pt(0, r)); g.Pin(Pt(na, r)); }
            return;
        }
        // In plan, centred on the origin: the flights run between x = -L/2 and +L/2, the left levels reach Left Level
        // Width beyond -L/2 and the right levels Right Level Width beyond +L/2; across Y the -Y lane (Width 1), the
        // opening, and the +Y lane (Width 2). Staircase 1: one flight a story in the +Y lane, from +L/2 up toward -L/2,
        // and a floor at every story level round the hole the flight and the opening leave. Staircase 2: up the +Y lane
        // to a left landing at half height, then up the -Y lane to a right landing at the story level. Everything is
        // meshed at Max Mesh Spacing (in plan); pinned at the first flight's foot, at the outer corners of every floor
        // and landing, and at the top's corner (+L/2, +Y edge).
        int n = f.Count("stories", 4);
        double h = f.N("story_height", 3), left = f.N("left_width", 3), run = f.Len("stair_length", 6), right = f.N("right_width", 3),
            gap = f.N("opening", 1), w1 = f.Len("width_1", 2), w2 = f.Len("width_2", 2), mesh = f.Len("max_mesh", 0.5);
        if (Math.Abs(h) < 1e-9) throw new ArgumentException("The story height is not 0.");
        if (left < 0 || right < 0 || gap < 0) throw new ArgumentException("The level widths and the opening are 0 or more.");
        double xa = -run / 2, xb = run / 2, xl = xa - left, xr = xb + right;
        double ya0 = -gap / 2 - w1, ya1 = -gap / 2, yb0 = gap / 2, yb1 = gap / 2 + w2;
        void Box(double x0, double y0, double x1, double y1, double z)
        {
            if (x1 - x0 < 1e-9 || y1 - y0 < 1e-9) return;
            Plate(g, x0, y0, x1, y1, z, mesh, areas);
            foreach (var x in new[] { x0, x1 }) foreach (var y in new[] { y0, y1 }) if (x == xl || x == xr) g.Pin(g.J(x, y, z));
        }
        for (var s = 0; s < n; s++)
        {
            double z0 = s * h, z1 = (s + 1) * h;
            if (type == "Staircase 1")
            {
                Flight(g, xb, yb0, z0, xa, yb1, z1, mesh, areas);
                Box(xl, ya0, xa, yb1, z1); Box(xb, ya0, xr, yb1, z1); Box(xa, ya0, xb, ya1, z1);
            }
            else
            {
                double zm = (z0 + z1) / 2;
                Flight(g, xb, yb0, z0, xa, yb1, zm, mesh, areas);
                Box(xl, ya0, xa, yb1, zm);
                Flight(g, xa, ya0, zm, xb, ya1, z1, mesh, areas);
                Box(xb, ya0, xr, yb1, z1);
            }
        }
        foreach (var y in Steps(yb0, yb1, mesh)) g.Pin(g.J(xb, y, 0));
        g.Pin(g.J(xb, yb1, n * h));
        g.Levels.AddRange(Enumerable.Range(0, n + 1).Select(s => s * h));
    }

    /// <summary>A sloped flight from (x0, y0) at z0 to (x1, y1) at z1, its slope along X, meshed.</summary>
    private static void Flight(Geo g, double x0, double y0, double z0, double x1, double y1, double z1, double mesh, string areas)
    {
        // Meshed by its length in plan, as SAP2000 does.
        int nu = Math.Max(1, (int)Math.Ceiling(Math.Abs(x1 - x0) / mesh - 1e-9));
        var vs = Steps(y0, y1, mesh);
        for (var i = 0; i < nu; i++) for (var j = 0; j + 1 < vs.Count; j++)
        {
            double xa = x0 + (x1 - x0) * i / nu, xb = x0 + (x1 - x0) * (i + 1) / nu, za = z0 + (z1 - z0) * i / nu, zb = z0 + (z1 - z0) * (i + 1) / nu;
            g.A([g.J(xa, vs[j], za), g.J(xb, vs[j], zb), g.J(xb, vs[j + 1], zb), g.J(xa, vs[j + 1], za)], areas);
        }
    }

    /// <summary>A level plate from (x0, y0) to (x1, y1) at z, meshed.</summary>
    private static void Plate(Geo g, double x0, double y0, double x1, double y1, double z, double mesh, string areas)
    {
        var xs = Steps(x0, x1, mesh); var ys = Steps(y0, y1, mesh);
        for (var i = 0; i + 1 < xs.Count; i++) for (var j = 0; j + 1 < ys.Count; j++)
            g.A([g.J(xs[i], ys[j], z), g.J(xs[i + 1], ys[j], z), g.J(xs[i + 1], ys[j + 1], z), g.J(xs[i], ys[j + 1], z)], areas);
    }

    private static List<double> Steps(double a, double b, double max)
    {
        int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(b - a) / max - 1e-9));
        return Enumerable.Range(0, n + 1).Select(k => a + (b - a) * k / n).ToList();
    }

    // ---- Storage Structures ----

    private static void Storage(Geo g, Form f, string type, string areas)
    {
        // A shell turned about Z through the Elevation/Diameter rows (the lowest first), each stretch between two rows
        // meshed at Max Spacing, Surface Z or finer (measured along the surface); pinned round the lowest ring. The
        // default rows and spacing are SAP2000 26.3's own (read from its forms and exports on Ahmed's PC, 2026-12-04).
        var rows = f.Profile.Count > 0 ? f.Profile.OrderBy(p => p.Elevation).ToList() : type switch
        {
            "Water Tower Type 1" => [(0, 3), (15, 3), (16, 10), (21, 10), (23, 2)],
            "Water Tower Type 2" => [(0, 6), (5, 3), (15, 3), (18, 15), (19, 15), (23, 2)],
            _ => [(0, 3), (8, 10), (27, 10), (30, 8)],
        };
        if (rows.Count < 2) throw new ArgumentException("Give two Elevation/Diameter rows or more.");
        for (var r = 0; r < rows.Count; r++)
        {
            if (rows[r].Size < 0) throw new ArgumentException("A diameter is 0 or more.");
            if (r > 0 && !(rows[r].Elevation > rows[r - 1].Elevation + 1e-9)) throw new ArgumentException("The elevations rise from row to row.");
        }
        int na = f.Count("divisions_angular", 16, 3); double max = f.Len("max_spacing_z", 1);
        var profile = new List<(double R, double Z)> { (rows[0].Size / 2, rows[0].Elevation) };
        for (var r = 1; r < rows.Count; r++)
        {
            var (z0, d0) = rows[r - 1]; var (z1, d1) = rows[r];
            var len = Math.Sqrt((z1 - z0) * (z1 - z0) + (d1 - d0) * (d1 - d0) / 4);
            int n = Math.Max(1, (int)Math.Ceiling(len / max - 1e-9));
            for (var k = 1; k <= n; k++) profile.Add(((d0 + (d1 - d0) * k / n) / 2, z0 + (z1 - z0) * k / n));
        }
        if (profile[0].R < 1e-9) throw new ArgumentException("The lowest diameter is above 0 (the structure stands on it).");
        Revolve(g, profile, 0, 360, na, areas);
        g.Levels.Clear(); g.Levels.AddRange(rows.Select(r => r.Elevation));
    }

    /// <summary>A frame's end releases: none; M2 and M3 at both ends; a 2D truss member's (T and M3 at the start, M3
    /// at the end); a 3D truss brace's (T, M2 and M3 at the start, M2 and M3 at the end).</summary>
    private enum Rel { None, Pinned, Truss2D, Truss3D }

    // ---- the joints, frames and shells, put into the model as the .s2k reader puts a SAP2000 model ----

    private sealed class Geo
    {
        public readonly List<(double X, double Y, double Z)> Joints = [];
        private readonly Dictionary<(long, long, long), int> index = [];
        public readonly List<(int I, int J, string Section, Rel Release)> Frames = [];
        public readonly List<(int[] Corners, string Section)> Areas = [];
        /// <summary>Solid Models: each solid's 8 joints in SAP2000's order.</summary>
        public readonly List<int[]> Solids = [];
        public readonly Dictionary<int, string> Restraints = [];
        public readonly List<double> Levels = [];
        private readonly List<double> gridX = [], gridY = [];

        private static long Key(double v) => (long)Math.Round(v / 1e-6);

        public int J(double x, double y, double z)
        {
            x = Clean(x); y = Clean(y); z = Clean(z);
            var k = (Key(x), Key(y), Key(z));
            if (index.TryGetValue(k, out var i)) return i;
            Joints.Add((x, y, z));
            return index[k] = Joints.Count - 1;
        }
        private static double Clean(double v) { var r = Math.Round(v, 9); return r == 0 ? 0 : r; }
        public (double X, double Y, double Z) Point(int j) => Joints[j];

        public void F(int i, int j, string section, Rel release = Rel.None)
        {
            if (i == j) return;
            if (Frames.Exists(f => f.I == i && f.J == j || f.I == j && f.J == i)) return;
            Frames.Add((i, j, section, release));
        }

        /// <summary>Splits the frame i-j at joint m once all frames are in (a K brace meets the middle of a ring above).</summary>
        public void Split(int i, int j, int m) => Splits.Add((i, j, m));
        public readonly List<(int I, int J, int M)> Splits = [];

        /// <summary>An area's auto mesh by number of elements (SAP2000's Area Auto Mesh Assignments), by area index.</summary>
        public readonly Dictionary<int, (int N1, int N2)> AreaMesh = [];
        public void A(int[] corners, string section, (int N1, int N2)? mesh = null)
        {
            var c = corners.Distinct().ToArray();
            if (c.Length >= 3) { if (mesh is { } n) AreaMesh[Areas.Count] = n; Areas.Add((c, section)); }
        }
        public void Pin(int j) { if (!Restraints.ContainsKey(j)) Restraints[j] = "UX UY UZ"; }
        public void Fix(int j) => Restraints[j] = "UX UY UZ RX RY RZ";
        public void Hold(int j, string dofs) => Restraints[j] = dofs;
        /// <summary>Solid Models: its grid lines with SAP2000's own names, along R and T when Cylindrical.</summary>
        public (bool Cylindrical, List<(string Id, double At)> X, List<(string Id, double At)> Y)? Named;
        public void GridX(IEnumerable<double> at) => gridX.AddRange(at);
        public void GridY(IEnumerable<double> at) => gridY.AddRange(at);

        /// <summary>Edit Grid...: the template's lines moved to the places given, everything on them with them and what stands between
        /// two lines in proportion.</summary>
        public void Regrid(double[]? x, double[]? y, double[]? z)
        {
            static List<double> Own(IEnumerable<double> v) => [.. v.Select(Clean).Distinct().OrderBy(a => a)];
            Func<double, double> To(string axis, List<double> was, double[]? now)
            {
                if (now is null) return v => v;
                if (now.Any(v => !double.IsFinite(v)) || now.Zip(now.Skip(1)).Any(p => p.Second - p.First < 1e-6)) throw new ArgumentException($"Edit Grid...: the {axis} lines go up from one to the next.");
                if (now.Length != was.Count) throw new ArgumentException($"Edit Grid...: the template has {was.Count} lines along {axis}, not {now.Length}. Change its number of bays, stories or divisions first.");
                return v =>
                {
                    if (was.Count == 1) return v - was[0] + now[0];
                    var i = Math.Clamp(was.FindLastIndex(a => a <= v + 1e-9), 0, was.Count - 2);
                    return now[i] + (v - was[i]) / (was[i + 1] - was[i]) * (now[i + 1] - now[i]);
                };
            }
            var fx = To("X", Own(gridX), x); var fy = To("Y", gridY.Count == 0 ? [0] : Own(gridY), y); var fz = To("Z", Own(Levels.Count > 0 ? Levels : Joints.Select(j => j.Z)), z);
            for (var i = 0; i < Joints.Count; i++) Joints[i] = (Clean(fx(Joints[i].X)), Clean(fy(Joints[i].Y)), Clean(fz(Joints[i].Z)));
            if (gridY.Count == 0 && y is not null) gridY.Add(0);
            foreach (var (list, to) in new[] { (gridX, fx), (gridY, fy), (Levels, fz) }) for (var i = 0; i < list.Count; i++) list[i] = Clean(to(list[i]));
        }

        private double[]? origin;
        private List<double> ownLevels = [];
        /// <summary>Locate Origin...: every joint moved and turned; the grid lines then go into the system CSYS1 the form names.</summary>
        public void Place(double[] o)
        {
            var at = At(o);
            ownLevels = Levels.Count > 0 ? [.. Levels] : [.. Joints.Select(j => Math.Round(j.Z, 9)).Distinct()];
            for (var i = 0; i < Joints.Count; i++) { var p = at(Joints[i]); Joints[i] = (Clean(p.X), Clean(p.Y), Clean(p.Z)); }
            var turned = Math.Abs(o[4]) > 1e-12 || Math.Abs(o[5]) > 1e-12;
            for (var i = 0; i < Levels.Count; i++) Levels[i] += o[2];
            if (turned) Levels.Clear();
            origin = o;
        }

        public void Into(StructuralModel m, bool gridlines)
        {
            // A hoop the K bracing split: the frames of a hoop made after the split go through its middle.
            foreach (var (i, j, mid) in Splits)
            {
                var k = Frames.FindIndex(f => f.I == i && f.J == j || f.I == j && f.J == i);
                if (k < 0) continue;
                var (_, _, section, release) = Frames[k];
                Frames.RemoveAt(k);
                F(i, mid, section, release); F(mid, j, section, release);
            }
            if (Joints.Count == 0) throw new ArgumentException("The template made nothing: check its numbers.");
            // The levels: the template's own (story levels, rings) where it has them, else every height a joint is at;
            // always the lowest and the highest joint.
            var zs = (Levels.Count > 0 ? Levels : Joints.Select(j => j.Z)).Append(Joints.Min(j => j.Z)).Append(Joints.Max(j => j.Z)).OrderBy(z => z).ToList();
            var levels = new List<double>();
            foreach (var z in zs) if (levels.Count == 0 || z - levels[^1] > 1e-4) levels.Add(Math.Round(z, 9));
            m.Stories = [new Story { Name = "Z1", Elevation = levels[0] }];
            for (var i = 1; i < levels.Count; i++) m.Stories.Add(new Story { Name = "Z" + (i + 1).ToString(CultureInfo.InvariantCulture), Height = Math.Round(levels[i] - levels[i - 1], 9) });
            var names = m.Stories.Select(s => s.Name).ToList();
            if (gridlines)
            {
                // A template in the X-Z plane has its one Y line at 0 (SAP2000's own 2D Trusses and Beam, 2026-12-23).
                if (gridX.Count > 0 && gridY.Count == 0) gridY.Add(0);
                var n = 0;
                var lines = gridX.Distinct().OrderBy(v => v).Select(x => ("X", "X" + (++n).ToString(CultureInfo.InvariantCulture), x)).ToList();
                n = 0;
                lines.AddRange(gridY.Distinct().OrderBy(v => v).Select(y => ("Y", "Y" + (++n).ToString(CultureInfo.InvariantCulture), y)));
                if (Named is { } own)
                    lines = [.. own.X.DistinctBy(l => Math.Round(l.At, 9)).OrderBy(l => l.At).Select(l => (own.Cylindrical ? "R" : "X", l.Id, Clean(l.At))), .. own.Y.DistinctBy(l => Math.Round(l.At, 9)).OrderBy(l => l.At).Select(l => (own.Cylindrical ? "T" : "Y", l.Id, Clean(l.At)))];
                if (origin is not null)
                {
                    n = 0;
                    System(m, "CSYS1", origin, lines.Concat(ownLevels.OrderBy(v => v).Select(z => ("Z", "Z" + (++n).ToString(CultureInfo.InvariantCulture), z))));
                }
                else if (Named is { Cylindrical: true }) System(m, "GLOBAL", new double[6], lines); // SAP2000's arch makes GLOBAL itself cylindrical
                else foreach (var (dir, id, v) in lines) m.AddGrid(id, dir, v);
            }

            var plan = new Dictionary<(long, long, long), PlanPoint>();
            var at = new (int Level, PlanPoint Point)[Joints.Count];
            for (var j = 0; j < Joints.Count; j++)
            {
                var (x, y, z) = Joints[j];
                var level = levels.FindIndex(l => l >= z - 1e-4);
                if (level < 0) level = levels.Count - 1;
                var below = Math.Abs(levels[level] - z) <= 1e-4 ? 0 : Math.Round(levels[level] - z, 9);
                var key = (Key(x), Key(y), Key(below));
                if (!plan.TryGetValue(key, out var p))
                {
                    p = new PlanPoint { Name = (plan.Count + 1).ToString(CultureInfo.InvariantCulture), X = x, Y = y, Below = below };
                    plan[key] = p; m.Points.Add(p);
                }
                at[j] = (level, p);
            }

            var lineCount = 0;
            foreach (var (fi, fj, section, release) in Frames)
            {
                var (a, b) = (Joints[fi], Joints[fj]);
                var kind = Math.Abs(a.Z - b.Z) <= 1e-4 ? LineKind.Beam : Math.Abs(a.X - b.X) <= 1e-6 && Math.Abs(a.Y - b.Y) <= 1e-6 ? LineKind.Column : LineKind.Brace;
                // The frame keeps the template's direction (its releases are by end), except an upright one, which
                // the model draws from its bottom: then the ends' releases swap with it.
                var flip = kind != LineKind.Beam && a.Z > b.Z;
                var (i, j) = flip ? (fj, fi) : (fi, fj);
                var (wi, wj) = (at[i], at[j]);
                if (kind == LineKind.Beam && wi.Level != wj.Level) kind = LineKind.Brace;
                var label = (kind == LineKind.Beam ? "B" : kind == LineKind.Column ? "C" : "D") + (++lineCount).ToString(CultureInfo.InvariantCulture);
                m.Lines.Add(new LineObject { Label = label, Kind = kind, PointI = wi.Point.Name, PointJ = wj.Point.Name, StoriesBelowI = kind == LineKind.Beam ? 0 : wj.Level - wi.Level });
                var assign = new LineAssign { Label = label, Story = names[wj.Level], Section = section, Extra = [ModelEdit.LineAssignDefaults(kind)] };
                PropertyDefs.Remove(assign.Extra, "CARDINALPT"); // SAP2000's own templates: every frame at its centroid // SAP2000 itself
                string[] ri = release switch { Rel.Pinned => ["M2", "M3"], Rel.Truss2D => ["T", "M3"], Rel.Truss3D => ["T", "M2", "M3"], _ => [] };
                string[] rj = release switch { Rel.Pinned => ["M2", "M3"], Rel.Truss2D => ["M3"], Rel.Truss3D => ["M2", "M3"], _ => [] };
                if (ri.Length + rj.Length > 0) PropertyDefs.SetReleases(assign, flip ? rj : ri, flip ? ri : rj);
                m.LineAssigns.Add(assign);
            }

            var areaCount = 0;
            foreach (var (corners, section) in Areas)
            {
                var kind = KindOf(corners.Select(c => Joints[c]).ToList());
                var where = corners.Select(c => at[c]).ToList();
                var level = where.Max(w => w.Level);
                var label = (kind == AreaKind.Wall ? "W" : kind == AreaKind.Ramp ? "R" : "F") + (++areaCount).ToString(CultureInfo.InvariantCulture);
                m.Areas.Add(new AreaObject { Label = label, Kind = kind, PointNames = where.Select(w => w.Point.Name).ToList(), StoriesBelow = where.Select(w => level - w.Level).ToList() });
                var areaAssign = new AreaAssign { Label = label, Story = names[level], Section = section, Extra = [ModelEdit.AreaAssignDefaults(kind == AreaKind.Wall ? AreaKind.Wall : AreaKind.Floor)] };
                if (AreaMesh.TryGetValue(areaCount - 1, out var mesh))
                    areaAssign.Tables = new() { ["Area Auto Mesh Assignments"] = [new() { ["MeshType"] = "Number of Elements", ["MeshGroup"] = "ALL",
                        ["Number1"] = mesh.N1.ToString(CultureInfo.InvariantCulture), ["Number2"] = mesh.N2.ToString(CultureInfo.InvariantCulture),
                        ["LocalEdge"] = "No", ["LocalFace"] = "No", ["SuppEdge"] = "No", ["SuppFace"] = "No", ["SubMesh"] = "No" }] };
                m.AreaAssigns.Add(areaAssign);
            }

            foreach (var (j, dofs) in Restraints.OrderBy(r => r.Key))
                m.PointAssigns.Add(new PointAssign { Point = at[j].Point.Name, Story = names[at[j].Level], Restraint = dofs });
        }

        /// <summary>As the .s2k reader names an area: level a floor, upright a wall, else a ramp.</summary>
        private static AreaKind KindOf(List<(double X, double Y, double Z)> c)
        {
            double x = 0, y = 0, z = 0;
            for (var i = 0; i < c.Count; i++)
            {
                var a = c[i]; var b = c[(i + 1) % c.Count];
                x += a.Y * b.Z - a.Z * b.Y; y += a.Z * b.X - a.X * b.Z; z += a.X * b.Y - a.Y * b.X;
            }
            var n = Math.Sqrt(x * x + y * y + z * z);
            if (n < 1e-12) return AreaKind.Floor;
            return Math.Abs(z) / n > 0.999 ? AreaKind.Floor : Math.Abs(z) / n < 0.001 ? AreaKind.Wall : AreaKind.Ramp;
        }
    }
}
