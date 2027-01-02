namespace CsiProMax.Model;

/// <summary>
/// The assignments of Assign > Frame, Shell and Joint that ETABS's .e2k has no keyword for (added mass, output stations,
/// auto mesh, edge releases and constraints, insertion point and local axes of shells, material and thickness
/// overwrites, tension and compression limits, panel zones, ...): ETABS 23's own assignment tables, with the fields and
/// field names its "Table and Field Keys" give (2026-11-26). An object keeps its rows in <see cref="Assign.Tables"/> by
/// the full table name, without Story, Label and UniqueName; they go into ETABS through its database tables, and into
/// SAP2000's .s2k where SAP2000 has a table for them.
/// </summary>
public static class AssignTables
{
    /// <summary>Each table: which objects it is for (frame, area, joint) and its fields with the names the program shows.</summary>
    public static readonly IReadOnlyDictionary<string, (string Kind, (string Key, string Label)[] Fields)> Tables = WithOverwrites(new Dictionary<string, (string, (string, string)[])>(StringComparer.OrdinalIgnoreCase)
    {
        [EndOffsets] = ("frame", [("OffsetOpt", "Offset Option"), ("OffsetI", "Offset I"), ("OffsetJ", "Offset J"), ("RigidFact", "Rigid Factor"), ("SelfWtOpt", "Self Weight Option")]),
        ["Frame Assignments - Additional Mass"] = ("frame", [("AddedMass", "Added Mass")]),
        ["Frame Assignments - Advanced Nonprismatic Section Parameters"] = ("frame", [("ClearLength", "Clear Length"), ("RelDist", "Relative Distance")]),
        ["Frame Assignments - Column Splice Overwrites"] = ("frame", [("SpliceOpt", "Splice Option"), ("SpliceHt", "Splice Height")]),
        ["Frame Assignments - Floor Cracking"] = ("frame", [("Consider", "Consider for Cracking")]),
        ["Frame Assignments - Frame Auto Mesh Options"] = ("frame", [("AutoMesh", "Auto Mesh"), ("AtIntJoints", "At Intermediate Joints"), ("AtIntersect", "At Intersections"), ("MinNumber", "Min Number?"), ("NumSegments", "Number Segments"), ("MaxLength", "Max Length?"), ("SegLength", "Segment Length")]),
        ["Frame Assignments - Frame Floor Meshing Option"] = ("frame", [("MeshOption", "Offset Option")]),
        ["Frame Assignments - Material Overwrites"] = ("frame", [("Material", "Material")]),
        // Assign > Frame > Insertion Point beyond the cardinal point (the .e2k's CARDINALPT): mirror, joint offsets, stiffness transform.
        [Insertion] = ("frame", [("Mirror2", "Mirror2"), ("Mirror3", "Mirror3"), ("OffsetCSys", "Offset CSys"), ("XI", "XI"), ("YI", "YI"), ("ZI", "ZI"), ("XJ", "XJ"), ("YJ", "YJ"), ("ZJ", "ZJ"), ("NoTransform", "No Transform Stiffness")]),
        // Assign > Frame > Releases/Partial Fixity: the springs of the partial fixity at a released end (ETABS 23.2's table).
        [PartialFixity] = ("frame", PropertyDefs.Releases.SelectMany(r => new[] { (r + "ISpring", r + "I Spring"), (r + "JSpring", r + "J Spring") }).ToArray()),
        [MomentBeam.Table] = ("frame", [("Type", "Type"), ("ConnLoc", "Connection Location"), ("SidePlOpt", "Sideplate Option"), ("RBSOption", "RBS Option"), ("x1", "x1"), ("x2", "x2"), ("x3", "x3"), ("a", "a"), ("b", "b"), ("c", "c")]),
        ["Frame Assignments - Output Stations"] = ("frame", [("StationOpt", "Station Option"), ("MaxSpacing", "Max Spacing"), ("MinStations", "Min Stations")]),
        ["Frame Assignments - Rebar Ratio For Creep Analysis"] = ("frame", [("RebarOpt", "Rebar Option"), ("UserRatio", "User Ratio")]),
        ["Frame Assignments - Hinge - Overwrites"] = ("frame", [("AutoDivide", "Auto Subdivide"), ("RelLength", "Relative Length"), ("UseHngLenOW", "Use Hinge Length Overwrite"), ("NoDropLoad", "Does Not Drop Load"), ("StiffRatio", "Limiting Neg Stiffness Ratio")]),
        ["Frame Assignments - Tension and Compression Limits"] = ("frame", [("IncludeTens", "Include Tension Limit"), ("TensLimit", "Tension Limit"), ("IncludeComp", "Include Compression Limit"), ("CompLimit", "Compression Limit")]),
        ["Area Assignments - Additional Mass"] = ("area", [("AddedMass", "Added Mass")]),
        ["Area Assignments - Auto Edge Constraints"] = ("area", [("Constraint", "Constraint")]),
        ["Area Assignments - Edge Releases"] = ("area", [("EdgeNumber", "Edge Number"), ("PointLabels", "Point Labels"), ("RInShear", "Release In Plane Shear"), ("RDirForce", "Release In Plane Direct Force"), ("ROutShear", "Release Out of Plane Shear"), ("RBending", "Release Bending"), ("RTwisting", "Release Twisting"), ("SInShear", "Spring In Plane Shear"), ("SDirForce", "Spring In Plane Direct Force"), ("SOutShear", "Spring Out of plane Shear"), ("SBending", "Spring Bending"), ("STwisting", "Spring Twisting")]),
        ["Area Assignments - Floor Auto Mesh Options"] = ("area", [("MeshOption", "Mesh Option"), ("N1", "N1"), ("N2", "N2"), ("AtBeams", "At Beams"), ("AtWalls", "At Walls"), ("AtGrids", "At Grids"), ("Submesh", "Submesh"), ("SubmeshSize", "Submesh Size"), ("Restraints", "Add Restraints")]),
        ["Area Assignments - Floor Cracking"] = ("area", [("Consider", "Consider for Cracking")]),
        ["Area Assignments - Insertion Point"] = ("area", [("CardinalPt", "Cardinal Point"), ("CoordSys", "Coordinate System"), ("PointNumber", "Point Number"), ("PointLabel", "Point Label"), ("PointName", "Point Unique Name"), ("Offset1", "Offset1"), ("Offset2", "Offset2"), ("Offset3", "Offset3"), ("Transform", "Transform")]),
        ["Area Assignments - Local Axes"] = ("area", [("Angle", "Angle")]),
        ["Area Assignments - Material Overwrites"] = ("area", [("Material", "Material")]),
        // On a null line, not an area: its UniqueName is the line's (ETABS 23.2, the J export of 2026-11-26).
        ["Area Assignments - Slab Line Releases"] = ("frame", [("ShearL", "Shear Left"), ("MomentL", "Moment Left"), ("ShearR", "Shear Right"), ("MomentR", "Moment Right")]),
        ["Area Assignments - Slab Rib Locations"] = ("area", [("X", "X"), ("Y", "Y")]),
        ["Area Assignments - Thickness Overwrites"] = ("area", [("PointNumber", "Point Number"), ("PointLabel", "Point Label"), ("PointName", "Point Unique Name"), ("Thickness", "Thickness Overwrite")]),
        ["Area Assignments - Wall Auto Mesh Options"] = ("area", [("MeshOption", "Mesh Option"), ("Nv", "Nv"), ("Nh", "Nh"), ("Restraints", "Add Restraints")]),
        ["Area Assignments - Wall Rebar Ratio for Creep Analysis"] = ("area", [("RebarOption", "Vertical Rebar Option"), ("UserRatio", "User Ratio")]),
        ["Joint Assignments - Additional Mass"] = ("joint", [("MassXY", "Mass X and Y"), ("MassZ", "MassZ"), ("MMIX", "MMI X"), ("MMIY", "MMI Y"), ("MMIZ", "MMI Z")]),
        ["Joint Assignments - Floor Meshing Option"] = ("joint", [("IncludeInMesh", "IncludeInMesh")]),
        // SAP2000's own (SAP2000 26.3 export, 2026-11-26): an edge release is a row per released direction of an edge.
        ["Area Edge Release Assignments"] = ("area", [("Edge", "Edge"), ("ReleasedDOF", "Released DOF"), ("StiffTrans", "Translational Stiffness"), ("StiffRot", "Rotational Stiffness")]),
        ["Joint Panel Zone Assignments"] = ("joint", [("PZFrom", "Properties"), ("DoublerPl", "Doubler Plate Thickness"), ("MajorStiff", "Spring Major Stiffness"), ("MinorStiff", "Spring Minor Stiffness"),
            ("PZLink", "Link Property"), ("PZConnect", "Connectivity"), ("AxesFrom", "Local Axes From"), ("PZAxesAngle", "Local Axis Angle")]),
        ["Joint Assignments - Panel Zone"] = ("joint", [("PanelZone", "Panel Zone Assignment"), ("GenPanelZone", "Generated PanelZone")]),
        // Joint Load Assignment - Force's "Size of Load for Punching Shear" (X and Y Dimension), per load pattern; the
        // forces themselves are the .e2k's POINTLOAD lines.
        [JointForceSize] = ("joint", [("LoadPattern", "Load Pattern"), ("XDim", "X Dimension"), ("YDim", "Y Dimension")]),
        // ETABS 23.2's Assign > Frame and Shell Loads beyond the .e2k's LINELOAD and AREALOAD lines: temperature gradients
        // and joint temperatures, non-uniform shell loads, wind pressure coefficients and open structure wind (full rows,
        // a row per load pattern where the table has one).
        [FrameTemperature] = ("frame", [("LoadPattern", "Load Pattern"), ("TempType", "Temperature Type"), ("Temp", "Temperature"), ("TempGrad2", "Temperature Gradien 2-2"), ("TempGrad3", "Temperature Gradien 3-3"), ("JointTemp", "Include Joint Temp")]),
        ["Frame Loads Assignments - Open Structure Wind Parameters"] = ("frame", [("IsLoaded", "Is Loaded"), ("IceThick", "Ice Thickness"), ("CoeffType", "Coefficient Type"), ("UserCoeff", "User Coefficient")]),
        [AreaTemperature] = ("area", [("LoadPattern", "Load Pattern"), ("TempType", "Temperature Type"), ("TempChange", "Temperature Change"), ("TempGrad3", "Temperature Gradien 3-3"), ("IncludeJts", "Include Joints")]),
        [AreaLoadSet] = ("area", [("LoadSet", "Load Set")]),
        ["Area Load Assignments - Non-uniform"] = ("area", [("LoadPattern", "Load Pattern"), ("Dir", "Direction"), ("A", "A"), ("B", "B"), ("C", "C"), ("D", "D"), ("Restriction", "Restrictions")]),
        ["Area Load Assignments - Wind Pressure Coefficients"] = ("area", [("LoadPattern", "Load Pattern"), ("Dir", "Direction"), ("Cp", "Cp")]),
        // Assign > Shell > Wall Hinge and Reinforcement for Wall Hinge (ETABS 23.2).
        ["Area Assignments - Wall Hinge - Auto Fiber PM3"] = ("area", [("HingeProp", "Hinge Property"), ("HingeType", "Hinge Type"), ("SaveFibResp", "Save Fiber Resp?")]),
        ["Area Assignments - Wall Hinges"] = ("area", [("AlignedWith", "Aligned With"), ("VertPM3", "Vertical PM3"), ("HorizPM3", "Horizontal PM3"), ("S11PM3", "S11 PM3"), ("S22PM3", "S22 PM3"), ("ShearMat", "Shear Material"), ("RotAngle", "Rotation Angle"), ("SaveFibResp", "Save Fiber Resp?")]),
        ["Area Assignments - Wall Hinge Reinforcement"] = ("area", WallHingeRebarFields()),
        // Design > ... > Lateral Bracing and a composite beam's own stud sections, a row for each point or part of the frame (ETABS 23.2's
        // tables, all importable; Ahmed 2026-12-30). No save of ETABS's shows them, so they travel as DesignKept says.
        ["Steel Frame Lateral Bracing - Point"] = ("frame", PointBracing()), ["Steel Frame Lateral Bracing - Uniform"] = ("frame", UniformBracing()),
        ["Composite Beam Construction Bracing - Point"] = ("frame", PointBracing()), ["Composite Beam Construction Bracing - Uniform"] = ("frame", UniformBracing()),
        ["Composite Beam Strength Bracing - Point"] = ("frame", PointBracing()), ["Composite Beam Strength Bracing - Uniform"] = ("frame", UniformBracing()),
        ["Composite Beam Additional Sections With Studs"] = ("frame", [.. UniformBracing().Where(f => f.Item1 != "Type"), ("NumStuds", "Number of Studs")]),
    });

    private static (string, string)[] PointBracing() => [("Type", "Bracing Type"), ("DistType", "Distance Type"), ("RelDist", "Rel Distance"), ("AbsDist", "Abs Distance")];
    private static (string, string)[] UniformBracing() => [("Type", "Bracing Type"), ("DistType", "Distance Type"), ("RelDistS", "Rel Dist Start"), ("RelDistE", "Rel Dist End"), ("AbsDistS", "Abs Dist Start"), ("AbsDistE", "Abs Dist End")];

    /// <summary>The concrete shell design overwrites of an area (ETABS 23.2's one code, Eurocode 2-2004).</summary>
    public const string ShellOverwrites = "Concrete Shell Overwrites - ";

    /// <summary>The concrete shell overwrites ETABS keeps in the area's own record (S3 of ETABS Ultimate 23.2, 2026-12-30; the design section and the
    /// number of layers UL3, 2026-12-31): the four covers first.</summary>
    public static readonly string[] ShellPlaced = ["CoverTop1", "CoverTop2", "CoverBot1", "CoverBot2", "CShrDes", "DesignSect", "LongBarLayer"];

    /// <summary>True for an overwrite of a design row the .EDB itself has a place for.</summary>
    public static bool HasShellPlace(string table, string field) => table.StartsWith(ShellOverwrites, StringComparison.OrdinalIgnoreCase) && ShellPlaced.Contains(field, StringComparer.OrdinalIgnoreCase);

    /// <summary>A frame's bracing or stud section table, or an area's concrete shell overwrites: design input no save of ETABS's shows a
    /// place for in its own file, so a whole row travels as DesignKept says.</summary>
    public static bool IsDesignRows(string table) => table.StartsWith(ShellOverwrites, StringComparison.OrdinalIgnoreCase) || table.Contains(" Bracing - ", StringComparison.OrdinalIgnoreCase) || table.Equals("Composite Beam Additional Sections With Studs", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Design > ... > View/Revise Overwrites: each design code's overwrite table of the program (ETABS 23.2's and
    /// SAP2000 26.3's), an object's rows like the other assignments (Ahmed 2026-11-27, every form).
    /// </summary>
    private static Dictionary<string, (string, (string, string)[])> WithOverwrites(Dictionary<string, (string, (string, string)[])> tables)
    {
        foreach (var target in new[] { ProgramOptions.Etabs, ProgramOptions.Sap2000 })
            foreach (var (table, fields) in ProgramForms.OverwriteCatalog(target))
                tables[table] = (table == ProgramForms.SlabOverwrites || table.StartsWith(ShellOverwrites, StringComparison.Ordinal) ? "area" : "frame", fields.Select(f => (f.Key, f.Label)).ToArray());
        // SAP2000's own per-object tables (SapObjectTables), each field by SAP2000's own name.
        foreach (var (table, t) in SapObjectTables.Tables) tables[table] = (t.Kind, t.Fields.Select(f => (f, f)).ToArray());
        return tables;
    }

    /// <summary>
    /// Assign > Frame > Frame Floor Meshing Option. The .e2k's FLOORMESH word on the frame's line holds it, as ETABS 23.2 writes it (OW00 of the
    /// steel examples), so an object has the word and no row: one place for the forms, the .e2k and the program's own file (Ahmed 2026-12-24).
    /// ETABS's list of table fields names the three options: Program Determined, Include in Mesh, Exclude from Mesh.
    /// </summary>
    public const string FrameInMesh = "Frame Assignments - Frame Floor Meshing Option", FloorMeshWord = "FLOORMESH", InMesh = "Include in Mesh", NotInMesh = "Exclude from Mesh";

    /// <summary>What an option's words mean: true for included, false for left out, null for Program Determined or none.</summary>
    public static bool? InFloorMesh(string? option) => (option ?? "").Trim() is var o && o.StartsWith("Include", StringComparison.OrdinalIgnoreCase) ? true
        : o.StartsWith("Exclude", StringComparison.OrdinalIgnoreCase) || o.StartsWith("Do Not Include", StringComparison.OrdinalIgnoreCase) ? false : null;

    /// <summary>A frame's option: from the word, or from the row a model saved by an earlier version still has.</summary>
    public static bool? InFloorMesh(Assign a) => a.Tables?.GetValueOrDefault(FrameInMesh) is [var row, ..] ? InFloorMesh(row.GetValueOrDefault("MeshOption"))
        : PropertyDefs.Value(a.Extra, FloorMeshWord) is { } word ? E2k.E2kText.Unquote(word).Equals("Yes", StringComparison.OrdinalIgnoreCase) : null;

    public static void SetFloorMesh(Assign a, bool? include)
    {
        PropertyDefs.Put(a.Extra, FloorMeshWord, include is { } on ? E2k.E2kText.Quote(on ? "Yes" : "No") : null);
        if (a.Tables?.Remove(FrameInMesh) == true && a.Tables.Count == 0) a.Tables = null;
    }

    /// <summary>End length offsets: the lengths and the rigid zone factor are the .e2k's own words (LENGTHOFFI, LENGTHOFFJ,
    /// RIGIDZONE), so only the self weight option, which has no word, is kept as a row (every-button sweep 2026-12-30: the
    /// form was refused, as the table was missing here).</summary>
    public const string EndOffsets = "Frame Assignments - End Length Offsets";
    public static readonly string[] SelfWeightOptions = ["Auto", "Full Length", "Clear Length"];

    /// <summary>A frame's self weight option: its place in <see cref="SelfWeightOptions"/>.</summary>
    public static int SelfWeightOf(Assign? a) => a?.Tables?.GetValueOrDefault(EndOffsets) is [var row, ..] ? Math.Max(0, Array.IndexOf(SelfWeightOptions, row.GetValueOrDefault("SelfWtOpt"))) : 0;

    static void SetEndOffsets(Assign a, Dictionary<string, string>? row)
    {
        var said = row?.GetValueOrDefault("SelfWtOpt") is { Length: > 0 } s ? s : "Auto";
        var weight = Array.FindIndex(SelfWeightOptions, o => o.Equals(said, StringComparison.OrdinalIgnoreCase));
        if (weight < 0) throw new ArgumentException($"'{EndOffsets}' has no self weight option '{said}'. Its options: {string.Join(", ", SelfWeightOptions)}.");
        var option = row?.GetValueOrDefault("OffsetOpt");
        if (row is null || option is { Length: > 0 } && option.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
            foreach (var word in new[] { "LENGTHOFFI", "LENGTHOFFJ", "RIGIDZONE" }) PropertyDefs.Put(a.Extra, word, null);
        else
            foreach (var (field, word) in new[] { ("OffsetI", "LENGTHOFFI"), ("OffsetJ", "LENGTHOFFJ"), ("RigidFact", "RIGIDZONE") })
                if (row.GetValueOrDefault(field) is { Length: > 0 } given)
                    PropertyDefs.Put(a.Extra, word, E2k.E2kText.TryNumber(given, out var v) && v >= 0 ? E2k.E2kText.Number(v) : throw new ArgumentException($"'{EndOffsets}': {field} is a number, 0 or more, not '{given}'."));
        a.Tables ??= new(StringComparer.OrdinalIgnoreCase);
        if (weight == 0) a.Tables.Remove(EndOffsets);
        else a.Tables[EndOffsets] = [new() { ["SelfWtOpt"] = SelfWeightOptions[weight] }];
    }

    /// <summary>The row with the lengths its words say, as the program's table has it.</summary>
    static Dictionary<string, string> EndOffsetRow(Assign a)
    {
        var (i, j, rigid) = (PropertyDefs.Value(a.Extra, "LENGTHOFFI"), PropertyDefs.Value(a.Extra, "LENGTHOFFJ"), PropertyDefs.Value(a.Extra, "RIGIDZONE"));
        return new() { ["OffsetOpt"] = (i ?? j ?? rigid) is null ? "Auto" : "User", ["OffsetI"] = i ?? "0", ["OffsetJ"] = j ?? "0", ["RigidFact"] = rigid ?? "0", ["SelfWtOpt"] = SelfWeightOptions[SelfWeightOf(a)] };
    }

    /// <summary>An object's rows as the forms and tables show them, the one its word holds with them.</summary>
    public static IReadOnlyDictionary<string, List<Dictionary<string, string>>> Shown(Assign a)
    {
        var shown = ShownByOthers(a);
        // What a saved file holds as words: the form opened on its defaults and could not take the value off again (2027-01-02).
        foreach (var (table, row) in WordRows(a))
            if (!shown.ContainsKey(table)) shown = new Dictionary<string, List<Dictionary<string, string>>>(shown, StringComparer.OrdinalIgnoreCase) { [table] = [row] };
        if (a is not LineAssign || shown.ContainsKey(MomentBeam.Table) || MomentBeam.Of(a) is not { } type) return shown;
        return new Dictionary<string, List<Dictionary<string, string>>>(shown, StringComparer.OrdinalIgnoreCase) { [MomentBeam.Table] = [type.Row()] };
    }

    static IReadOnlyDictionary<string, List<Dictionary<string, string>>> ShownByOthers(Assign a)
    {
        if (SelfWeightOf(a) > 0)
        {
            var with = new Dictionary<string, List<Dictionary<string, string>>>(a.Tables!, StringComparer.OrdinalIgnoreCase) { [EndOffsets] = [EndOffsetRow(a)] };
            if (InFloorMesh(a) is { } meshed) with[FrameInMesh] = [new() { ["MeshOption"] = meshed ? InMesh : NotInMesh }];
            return with;
        }
        if (a is not LineAssign || InFloorMesh(a) is not { } include) return a.Tables ?? new(StringComparer.OrdinalIgnoreCase);
        return new Dictionary<string, List<Dictionary<string, string>>>(a.Tables ?? [], StringComparer.OrdinalIgnoreCase) { [FrameInMesh] = [new() { ["MeshOption"] = include ? InMesh : NotInMesh }] };
    }

    /// <summary>A frame's own nonprismatic parameters: the clear length and the relative distance its start has on it.</summary>
    public const string Nonprismatic = "Frame Assignments - Advanced Nonprismatic Section Parameters";
    const string Splice = "Frame Assignments - Column Splice Overwrites", FrameCreep = "Frame Assignments - Rebar Ratio For Creep Analysis", WallCreep = "Area Assignments - Wall Rebar Ratio for Creep Analysis";
    public static readonly string[] NonprismaticWords = ["NPCLEARLENGTH", "NPSTARTRD"];
    static readonly Dictionary<string, string[]> RowWords = new(StringComparer.OrdinalIgnoreCase)
        { [Nonprismatic] = NonprismaticWords, [Splice] = ["COLSPLICEOVERWRITE", "COLSPLICEHEIGHT"], [FrameCreep] = ["REBARRATIOUSER"], [WallCreep] = ["REBARRATIOUSER"] };

    /// <summary>The row of a frame's nonprismatic parameters, from its words; null when it has the default ones.</summary>
    public static Dictionary<string, string>? NonprismaticRow(Assign a) => PropertyDefs.Value(a.Extra, "NPCLEARLENGTH") is { } clear
        ? new() { ["ClearLength"] = clear, ["RelDist"] = PropertyDefs.Value(a.Extra, "NPSTARTRD") ?? "0" } : null;

    static IEnumerable<(string Table, Dictionary<string, string> Row)> WordRows(Assign a)
    {
        if (a is LineAssign && NonprismaticRow(a) is { } own) yield return (Nonprismatic, own);
        if (a is LineAssign && PropertyDefs.Value(a.Extra, "COLSPLICEOVERWRITE")?.Trim('"') is { } splice)
            yield return (Splice, splice == "None" ? new() { ["SpliceOpt"] = "No Splice" } : new() { ["SpliceOpt"] = "User Splice Height", ["SpliceHt"] = PropertyDefs.Value(a.Extra, "COLSPLICEHEIGHT") ?? "0" });
        if (PropertyDefs.Value(a.Extra, "REBARRATIOUSER") is { } ratio)
            yield return a is LineAssign ? (FrameCreep, new() { ["RebarOpt"] = "User", ["UserRatio"] = ratio }) : (WallCreep, new() { ["RebarOption"] = "User", ["UserRatio"] = ratio });
    }

    public const string PartialFixity = "Frame Assignments - Releases and Partial Fixity";
    public const string Insertion = "Frame Assignments - Insertion Point";
    public const string JointForceSize = "Joint Loads Assignments - Force";
    public const string FrameTemperature = "Frame Loads Assignments - Temperature";
    public const string AreaTemperature = "Area Load Assignments - Temperature";
    public const string AreaLoadSet = "Area Load Assignments - Uniform Load Sets";
    // A method, not a field: the table catalogue above is built first (CS8601 trap of static field order).
    private static (string, string)[] WallHingeRebarFields() => "ReinfOption=Reinforcement Option|VertRebar=Vertical Rebar Ratio|VertRebarMat=Vertical Rebar Material|HorizRebar=Horizontal Rebar Ratio|HorizRebarMat=Horizontal Rebar Material|WallDesignType=Wall Design Type|RebarMatFlex=Rebar Material Flexure|RebarMatShear=Rebar Material Shear|ClearCover=Clear Cover|StartZoneSize=Start Zone Size|EndZoneSize=End Zone Size|FlexBarSizeS=Flexural Rebar Size in Start Zone|FlexNumBarsS=Number of Flexural Rebars in Start Zone|FlexBarSizeC=Flexural Rebar Size in Center Zone|FlexBarSpacingC=Flexural Rebar Spacing in Center Zone|FlexBarSizeE=Flexural Rebar Size in End Zone|FlexNumBarsE=Number of Flexural Rebars in End Zone|FlexBarSizeT=Flexural Rebar Size at Top|FlexNumBarsT=Number of Flexural Rebars at Top|CoverToCenterT=Top Flexure Rebar Cover to Centre|FlexBarSizeB=Flexural Rebar Size at Bottom|FlexNumBarsB=Number of Flexural Rebars at Bottom|CoverToCenterB=Bototm Flexure Rebar Cover to Centre|ShearBarSizeS=Shear Rebar Size in Start Zone|ShearBarSpacingS=Shear Rebar Spacing in Start Zone|ShearRebarConfinedS=Shear Reinf. in Start Zone Confined?|ShearBarSizeC=Shear Rebar Size in Center Zone|ShearBarSpacingC=Number of Shear Rebars in Center Zone|ShearRebarConfinedC=Shear Reinf. in Central Zone Confined?|ShearBarSizeE=Shear Rebar Size in End Zone|ShearBarSpacingE=Shear Rebar Spacing in End Zone|ShearRebarConfinedE=Shear Reinf. in End Zone Confined?|ShearBarSizeSpand=Spandrel Shear Rebar Size|ShearBarSpacingSpand=Spandrel Shear Rebar Spacing|AddedBars=Additional Individual Bars"
        .Split('|').Select(f => f.Split('=')).Select(f => (f[0], f[1])).ToArray();

    /// <summary>The tables with a row per edge or corner of the object, not one row.</summary>
    public static readonly string[] ManyRows = [JointForceSize, FrameTemperature, AreaTemperature, "Area Load Assignments - Non-uniform", "Area Load Assignments - Wind Pressure Coefficients", "Area Edge Release Assignments", "Area Assignments - Edge Releases", "Area Assignments - Thickness Overwrites", "Area Assignments - Insertion Point", "Area Assignments - Wall Hinge - Auto Fiber PM3", "Area Assignments - Slab Rib Locations",
        .. SapObjectTables.Tables.Where(t => t.Value.Many).Select(t => t.Key)];

    /// <summary>An area's edge releases: ETABS's and SAFE's table (a row per edge), and SAP2000's (a row per released direction).</summary>
    public const string EdgeReleases = "Area Assignments - Edge Releases", SapEdgeReleases = "Area Edge Release Assignments";

    /// <summary>Gives an area's edge releases the numbers its edges have now that its corners run another way, or that a part of it
    /// has; null for an edge that is no more.</summary>
    /// <param name="now">An edge's number (from 1) from the one it had.</param>
    public static void RenumberEdges(AreaAssign a, Func<int, int?> now)
    {
        foreach (var (table, key) in new[] { (EdgeReleases, "EdgeNumber"), (SapEdgeReleases, "Edge") })
        {
            if (a.Tables?.GetValueOrDefault(table) is not { } rows) continue;
            var kept = new List<(int Edge, Dictionary<string, string> Row)>();
            foreach (var row in rows)
            {
                if (!int.TryParse(row.GetValueOrDefault(key), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var was)) { kept.Add((int.MaxValue, row)); continue; }
                if (now(was) is not { } edge) continue;
                var moved = new Dictionary<string, string>(row, StringComparer.Ordinal) { [key] = edge.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                moved.Remove("PointLabels"); // its two ends, in the old order
                kept.Add((edge, moved));
            }
            if (kept.Count == 0) a.Tables.Remove(table);
            else a.Tables[table] = [.. kept.OrderBy(k => k.Edge).Select(k => k.Row)];
        }
        if (a.Tables is { Count: 0 }) a.Tables = null;
    }

    /// <summary>The kind of objects an assignment is for.</summary>
    public static string KindOf(Assign a) => a switch { LineAssign => "frame", AreaAssign => "area", _ => "joint" };

    /// <summary>
    /// Checks and sets an object's rows: each table must be one of this kind's, each field one of the table's; a table
    /// given with no rows (or only empty values) is taken off. Values are kept as text, as the programs' tables hold them.
    /// </summary>
    public static void Set(Assign a, IReadOnlyDictionary<string, List<Dictionary<string, string>>> tables)
    {
        var kind = KindOf(a);
        foreach (var (table, rows) in tables)
        {
            if (!Tables.TryGetValue(table, out var t) || t.Kind != kind)
                throw new ArgumentException($"There is no {kind} assignment table '{table}'. The tables: {string.Join(", ", Tables.Where(x => x.Value.Kind == kind).Select(x => x.Key))}.");
            var name = Tables.Keys.First(k => k.Equals(table, StringComparison.OrdinalIgnoreCase));
            if (rows.Count > 1 && !ManyRows.Contains(name) && (!IsDesignRows(name) || ProgramForms.IsOverwrite(name))) throw new ArgumentException($"'{name}' holds one row for an object, not {rows.Count}.");
            foreach (var row in rows)
                foreach (var f in row.Keys)
                    if (!t.Fields.Any(x => x.Key.Equals(f, StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException($"'{name}' has no field '{f}'. Its fields: {string.Join(", ", t.Fields.Select(x => x.Key))}.");
            a.Tables ??= new(StringComparer.OrdinalIgnoreCase);
            var clean = rows.Select(r => r.Where(kv => kv.Value is not null).ToDictionary(kv => t.Fields.First(x => x.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)).Key, kv => kv.Value.Trim(), StringComparer.Ordinal))
                .Where(r => r.Values.Any(v => v.Length > 0)).ToList();
            if (name == FrameInMesh)
            {
                var option = clean.FirstOrDefault()?.GetValueOrDefault("MeshOption");
                if (InFloorMesh(option) is null && option is { Length: > 0 } && !option.StartsWith("Program", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"'{name}' has no option '{option}'. Its options: Program Determined, {InMesh}, {NotInMesh}.");
                SetFloorMesh(a, InFloorMesh(option));
                continue;
            }
            // These stand in the object's own words once the file is saved, so the row given, or none, takes the place of the words.
            if (RowWords.TryGetValue(name, out var words)) foreach (var w in words) PropertyDefs.Put(a.Extra, w, null);
            if (name == EndOffsets) { SetEndOffsets(a, clean.FirstOrDefault()); continue; }
            if (clean.Count == 0) a.Tables.Remove(name);
            else a.Tables[name] = clean;
            if (name == MomentBeam.Table)
            {
                if (MomentBeam.Of(clean.FirstOrDefault()) is { } type) a.Tables[name] = [type.Row()];
                MomentBeam.PutWords(a);
                if (clean.Count == 0) foreach (var w in MomentBeam.Words) PropertyDefs.Put(a.Extra, w, null);
            }
            // A joint has one set of springs in SAP2000: the row is all of it, in place of the spring read from the file and of the other kind.
            if (name.StartsWith("Joint Spring Assignments", StringComparison.OrdinalIgnoreCase))
            {
                PropertyDefs.Put(a.Extra, "SPRINGPROP", null);
                if (clean.Count > 0) foreach (var other in a.Tables.Keys.Where(k => k != name && k.StartsWith("Joint Spring Assignments", StringComparison.OrdinalIgnoreCase)).ToList()) a.Tables.Remove(other);
            }
        }
        if (a.Tables is { Count: 0 }) a.Tables = null;
    }

    /// <summary>An object's rows of a table; none when it has none.</summary>
    public static IReadOnlyList<Dictionary<string, string>> Rows(Assign a, string table) => a.Tables?.GetValueOrDefault(table) ?? [];

    /// <summary>The first row of an object's table, or an empty one.</summary>
    public static IReadOnlyDictionary<string, string> Row(Assign a, string table) =>
        a.Tables is not null && a.Tables.TryGetValue(table, out var rows) && rows.Count > 0 ? rows[0] : new Dictionary<string, string>();

    /// <summary>Every object's rows by table, each with its Story and Label first (a joint's label is its point).</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> Rows(StructuralModel model)
    {
        var all = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        void Take(Assign a, string label)
        {
            foreach (var (table, rows) in Shown(a))
                foreach (var row in rows)
                {
                    var full = new Dictionary<string, string>(StringComparer.Ordinal) { ["Story"] = a.Story, ["Label"] = label };
                    foreach (var (k, v) in row) full[k] = v;
                    (all.TryGetValue(table, out var list) ? list : all[table] = []).Add(full);
                }
        }
        foreach (var a in model.LineAssigns) Take(a, a.Label);
        foreach (var a in model.AreaAssigns) Take(a, a.Label);
        foreach (var a in model.PointAssigns) Take(a, a.Point);
        return all;
    }
}
