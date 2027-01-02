namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's own per-object assignment and load tables that the Modeler has no native field for (Assign > Joint,
/// Frame and Area forms, and their load forms): the table, the kind of object it is for, whether an object has several
/// rows (one per load pattern, face, edge or spring), and every field after the object's own name, exactly as SAP2000's
/// "Table and Field Keys" give them (project files field/table-keys/sap2000-26.3-field-names.txt). An object keeps its
/// rows in <see cref="Assign.Tables"/> by the table name; S2kReader reads them there, S2kWriter writes them back with the
/// object's name, so they follow the object through edits, renames and deletes. SAP2000 only: no other program has them.
/// </summary>
public static class SapObjectTables
{
    public static readonly IReadOnlyDictionary<string, (string Kind, bool Many, string[] Fields)> Tables = new Dictionary<string, (string, bool, string[])>(StringComparer.OrdinalIgnoreCase)
    {
        // Also read by the writer's own model (springs from spring properties, mass as ETABS's X-Y and Z): SAP2000's form keeps its own row.
        ["Joint Added Mass Assignments"] = ("joint", false, ["CoordSys", "Mass1", "Mass2", "Mass3", "MMI1", "MMI2", "MMI3", "AutoBridge", "BridgeObj"]),
        ["Joint Spring Assignments 1 - Uncoupled"] = ("joint", false, ["CoordSys", "U1", "U2", "U3", "R1", "R2", "R3"]),
        ["Joint Local Axes Assignments 1 - Typical"] = ("joint", false, ["AngleA", "AngleB", "AngleC", "AdvanceAxes"]),
        ["Joint Local Axes Assignments 2 - Advanced"] = ("joint", false, ["LocalPlane", "AxOption1", "AxCoordSys", "AxCoordDir", "AxVecJt1", "AxVecJt2", "PlOption1", "PlCoordSys", "CoordDir1", "CoordDir2", "PlVecJt1", "PlVecJt2", "AxVecX", "AxVecY", "AxVecZ", "PlVecX", "PlVecY", "PlVecZ"]),
        ["Joint Added Mass By Weight Assignments"] = ("joint", false, ["CoordSys", "Weight1", "Weight2", "Weight3", "WMI1", "WMI2", "WMI3", "AutoBridge", "BridgeObj"]),
        ["Joint Added Mass By Volume Assignments"] = ("joint", false, ["CoordSys", "Material", "Vol1", "Vol2", "Vol3", "VMI1", "VMI2", "VMI3", "AutoBridge", "BridgeObj"]),
        ["Joint Merge Number Assignments"] = ("joint", false, ["MergeNumber"]),
        ["Joint Pattern Assignments"] = ("joint", true, ["Pattern", "Value"]),
        ["Joint Spring Assignments 2 - Coupled"] = ("joint", true, ["CoordSys", "U1", "U1U2", "U2", "U1U3", "U2U3", "U3", "U1R1", "U2R1", "U3R1", "R1", "U1R2", "U2R2", "U3R2", "R1R2", "R2", "U1R3", "U2R3", "U3R3", "R1R3", "R2R3", "R3"]),
        ["Joint Punching Load Assignments"] = ("joint", false, ["JtActive", "Frame", "FrmActive", "UserFType", "FType", "UserSection", "Section", "Class", "Gap", "UserAngle", "Angle", "QqAxial", "QqMomIn", "QqMomOut", "QuAxial", "QuMomIn", "QuMomOut", "QfAxial", "QfMomIn", "QfMomOut", "PhiJAxial", "PhiJMomIn", "PhiJMomOut", "WeldThick", "Vwa", "PhiWeld", "L1OverL", "L2"]),
        ["Frame Auto Mesh Assignments"] = ("frame", false, ["AutoMesh", "AtJoints", "AtFrames", "NumSegments", "MaxLength", "MaxDegrees"]),
        ["Frame End Skew Angle Assignments"] = ("frame", false, ["SkewI", "SkewJ"]),
        ["Frame Fireproofing Assignments"] = ("frame", true, ["Type", "Thickness", "UserPerim", "TopFlange", "Density", "WtPerLen", "SelfWt", "GravLoad", "LoadPat"]),
        // Fields of SAP2000's Frame Section Assignments and Joint Coordinates tables, which the Engine fills itself: kept under names of
        // their own on the object and written into its row there (InRowOf). The target position is SAP2000's own, from Modify Undeformed Geometry.
        [Nonprismatic] = ("frame", false, ["NPSectType", "NPSectLen", "NPSectRD"]),
        [TargetPosition] = ("joint", false, ["TargetGX", "TargetGY", "TargetGZ", "TargetCase", "TargetStage", "TargetSF", "OriginalGX", "OriginalGY", "OriginalGZ", "SModeCase", "SModeNumber", "SModeDispl", "ModCSys", "ModDirX", "ModDirY", "ModDirZ"]),
        ["Frame Load Transfer Options"] = ("frame", false, ["Transfer"]),
        ["Frame Local Axes Assignments 2 - Advanced"] = ("frame", false, ["LocalPlane", "PlOption1", "PlCoordSys", "CoordDir1", "CoordDir2", "PlVecJt1", "PlVecJt2", "PlVecX", "PlVecY", "PlVecZ"]),
        ["Frame Output Station Assignments"] = ("frame", false, ["Cable", "StationType", "MinNumSta", "MaxStaSpcg", "AddAtElmInt", "AddAtPtLoad"]),
        ["Frame P-Delta Force Assignments"] = ("frame", true, ["CoordSys", "Direction", "Force"]),
        ["Frame Rebar Ratio For Creep Analysis Assignments"] = ("frame", false, ["IsUser", "UserRatio"]),
        ["Frame Spring Assignments"] = ("frame", true, ["Type", "Stiffness", "SimpleType", "LinkProp", "Dir1Type", "Dir", "Axis1Angle", "CoordSys", "VecX", "VecY", "VecZ", "Axis2Angle", "AutoBridge", "BridgeObj"]),
        ["Frame Material Temperatures"] = ("frame", false, ["Cable", "Tendon", "Temp", "JtPattern"]),
        ["Frame Offset Along Length Assignments"] = ("frame", false, ["Type", "LengthI", "LengthJ", "RigidFactor"]),
        ["Frame Hinge Assigns 00 - Hinge Distribution Type"] = ("frame", false, ["HgeDistrTyp", "IsHgeLenRel", "HgeLenRel", "HgeLenAbs", "IntgrType", "SpaceType", "MaxSpace", "NumHgeSpace", "HngAtEnds"]),
        ["Frame Hinge Assigns 02 - User Defined Properties"] = ("frame", true, ["HgeDistrTyp", "AssignProp", "GenHinge", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 03 - Auto Caltrans - Flexural Hinge"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "NumCurves", "NumPoints", "PFrom", "PCase", "PUser", "HingeLength", "Idealized", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 10 - Auto ASCE 41-13 - Concrete Beam"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "VFrom", "VCase", "VUser", "Conforming", "RatioFrom", "RatioUser", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 11 - Auto ASCE 41-13 - Concrete Column"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "PandVFrom", "PandVCase", "PUser", "V2User", "V3User", "FailureCond", "RatioFrom", "RatioUser", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 12 - Auto ASCE 41-13 - Steel Beam"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 13 - Auto ASCE 41-13 - Steel Column"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "PFrom", "PCase", "PUser", "DropLoad", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 14 - Auto ASCE 41-13 - Steel Brace"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 17 - Auto ASCE 41-17 - Concrete Beam"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "VFrom", "VCase", "VUser", "Conforming", "RatioFrom", "RatioUser", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 18 - Auto ASCE 41-17 - Concrete Column"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "PFrom", "PCaseGrav", "PCaseGravLt", "PUserGrav", "PUserGravLt", "ColBehavior", "ShrDmdOpt", "VyE2", "VyE3", "VyE2Ratio", "VyE3Ratio", "ShrRRatOpt", "UserShrRRat", "ShrRSpcOpt", "UserShrRSpc", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 19 - Auto ASCE 41-17 - Steel Beam"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 20 - Auto ASCE 41-17 - Steel Column"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "DOF", "PFrom", "PCase", "PUser", "DropLoad", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 21 - Auto ASCE 41-17 - Steel Brace"] = ("frame", true, ["HgeDistrTyp", "GenHinge", "BeyondE", "SaveFibResp", "DistType", "RelDist", "DistFromEnd", "AbsDist", "ActualRDist", "ActualDist", "LenOWType", "LenOWRel", "LenOWAbs"]),
        ["Frame Hinge Assigns 09 - Hinge Overwrites"] = ("frame", false, ["AutoDivide", "RelLength", "UseHngLenOW", "NoLoadDrop", "LimNegStiff"]),
        ["Frame Loads - Gravity"] = ("frame", true, ["Cable", "Tendon", "LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]),
        ["Frame Loads - Deformation"] = ("frame", true, ["Cable", "Tendon", "LoadPat", "IncludeU1", "IncludeU2", "IncludeU3", "IncludeR1", "IncludeR2", "IncludeR3", "U1", "U2", "U3", "R1", "R2", "R3"]),
        ["Frame Loads - Target Force"] = ("frame", true, ["Cable", "Tendon", "LoadPat", "IncludeP", "IncludeV2", "IncludeV3", "IncludeT", "IncludeM2", "IncludeM3", "P", "V2", "V3", "T", "M2", "M3", "RelLocP", "RelLocV2", "RelLocV3", "RelLocT", "RelLocM2", "RelLocM3"]),
        ["Frame Loads - Open Structure Wind"] = ("frame", true, ["Cable", "LoadPat", "CoordSys", "Type", "Dir", "DistType", "RelDistA", "RelDistB", "AbsDistA", "AbsDistB", "FOverLA", "FOverLB"]),
        // Assign > Frame Loads > Auto Wave Loading Parameters and Open Structure Wind Parameters (SAP2000 26.3's forms).
        ["Overwrites - Auto Wave Loads - Frame"] = ("frame", false, ["Cable", "LoadByWave", "LoadDisc", "MarineGrow", "DimForce2", "DimForce3", "DragCoeff", "InerCoeff", "Flooded", "LoadByWind", "ShapeCoeff", "IceThick", "ShieldFact"]),
        ["Overwrites - Auto Wind Loads - Frame"] = ("frame", false, ["Cable", "LoadByWind", "IceThick", "Cf"]),
        // The load tables the Modeler also has its own loads for (Native): a row it cannot hold as its own load (another
        // coordinate system, a distributed moment, a joint pattern, a gradient, a curvature) is kept here, written into
        // the same SAP2000 table beside the Modeler's own rows.
        ["Joint Loads - Force" + Kept] = ("joint", true, ["LoadPat", "CoordSys", "F1", "F2", "F3", "M1", "M2", "M3"]),
        ["Joint Loads - Ground Displacement" + Kept] = ("joint", true, ["LoadPat", "CoordSys", "U1", "U2", "U3", "R1", "R2", "R3"]),
        ["Frame Loads - Distributed" + Kept] = ("frame", true, ["LoadPat", "CoordSys", "Type", "Dir", "DistType", "RelDistA", "RelDistB", "AbsDistA", "AbsDistB", "FOverLA", "FOverLB", "MOverLA", "MOverLB"]),
        ["Frame Loads - Point" + Kept] = ("frame", true, ["LoadPat", "CoordSys", "Type", "Dir", "DistType", "RelDist", "AbsDist", "Force", "Moment"]),
        ["Frame Loads - Temperature" + Kept] = ("frame", true, ["Cable", "Tendon", "LoadPat", "Type", "Temp", "TempGrad2", "TempGrad3", "JtPattern", "AutoBridge", "BridgeObj"]),
        ["Frame Loads - Strain" + Kept] = ("frame", true, ["Cable", "Tendon", "LoadPat", "Component", "Strain", "Curvature", "JtPattern"]),
        ["Area Loads - Uniform" + Kept] = ("area", true, ["LoadPat", "CoordSys", "Dir", "UnifLoad"]),
        ["Area Loads - Temperature" + Kept] = ("area", true, ["LoadPat", "Type", "JtPattern", "Temp", "TempGrad3"]),
        ["Area Loads - Strain" + Kept] = ("area", true, ["LoadPat", "Component", "Strain", "Curvature", "JtPattern"]),
        ["Area Auto Mesh Assignments"] = ("area", false, ["MeshType", "MeshGroup", "Number1", "Number2", "Max1", "Max2", "PtsFromLine", "PtsFromPt", "RotAngle", "GenMaxSize", "LocalEdge", "LocalFace", "SuppEdge", "SuppFace", "SubMesh", "SubMeshSize"]),
        ["Area Edge Constraint Assignments"] = ("area", true, ["Edge", "Constrained"]),
        ["Area Local Axes Assignments 2 - Advanced"] = ("area", false, ["LocalPlane", "PlOption1", "PlCoordSys", "CoordDir1", "CoordDir2", "PlVecJt1", "PlVecJt2", "PlVecX", "PlVecY", "PlVecZ"]),
        ["Area Material Temperatures"] = ("area", false, ["JtPattern", "Temp"]),
        ["Area Overwrites - Thickness"] = ("area", false, ["ThickOver", "ThickPat", "ThickPatSF", "Thick1", "Thick2", "Thick3", "Thick4"]),
        ["Area Overwrites - Joint Offsets"] = ("area", false, ["OffsetOver", "OffsetPat", "OffsetPatSF", "Offset1", "Offset2", "Offset3", "Offset4"]),
        ["Area Rebar Ratio For Creep Analysis Assignments"] = ("area", false, ["UserRatio"]),
        ["Area Spring Assignments"] = ("area", true, ["Type", "Stiffness", "SimpleType", "LinkProp", "Face", "Dir1Type", "Dir", "NormalDir", "CoordSys", "VecX", "VecY", "VecZ", "Axis2Angle"]),
        ["Area Loads - Gravity"] = ("area", true, ["LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]),
        ["Area Loads - Pore Pressure"] = ("area", true, ["LoadPat", "JtPattern", "Pressure"]),
        ["Area Loads - Rotate"] = ("area", true, ["LoadPat", "AngularVel"]),
        ["Area Loads - Surface Pressure"] = ("area", true, ["LoadPat", "Face", "JtPattern", "Pressure"]),
        ["Area Loads - Uniform To Frame"] = ("area", true, ["LoadPat", "CoordSys", "Dir", "UnifLoad", "DistType"]),
        ["Area Loads - Wind Pressure Coefficients"] = ("area", true, ["LoadPat", "Windward", "Cp", "DistType", "XComponent", "YComponent", "ZComponent"]),
    };

    /// <summary>The load tables the Modeler also writes from its own loads keep their other rows under the table's name
    /// with this after it, so they never mix with the Modeler's own load tables; they go into the same SAP2000 table.</summary>
    public const string Kept = " (kept)";

    /// <summary>A nonprismatic section's own length and place along the frame (Default or Advanced), and a joint's target position.</summary>
    public const string Nonprismatic = "Frame Nonprismatic Section Assignments", TargetPosition = "Joint Target Position";

    /// <summary>The SAP2000 table whose row these fields stand in, null for a table of their own.</summary>
    public static string? InRowOf(string table) => table.Equals(Nonprismatic, StringComparison.OrdinalIgnoreCase) ? "FRAME SECTION ASSIGNMENTS" : table.Equals(TargetPosition, StringComparison.OrdinalIgnoreCase) ? "JOINT COORDINATES" : null;

    /// <summary>The fireproofing types in the words SAP2000's own field list gives (2026-12-30). The Engine's form wrote others before, which are read as these.</summary>
    public static readonly string[] FireproofingTypes = ["Sprayed (Auto Perimeter)", "Sprayed (User Perimeter)", "Concrete Encased"];

    public static string FireproofingType(string word) => word.Replace(" ", "").ToUpperInvariant() switch
    {
        "SPRAYEDAUTO" => FireproofingTypes[0], "SPRAYEDUSER" => FireproofingTypes[1], "CONCRETEBOX" => FireproofingTypes[2],
        _ => FireproofingTypes.FirstOrDefault(t => t.Equals(word.Trim(), StringComparison.OrdinalIgnoreCase)) ?? word,
    };

    public static bool IsNative(string table) => table.EndsWith(Kept, StringComparison.OrdinalIgnoreCase);

    /// <summary>The SAP2000 table a kept table's rows go into.</summary>
    public static string SapName(string table) => IsNative(table) ? Name(table)[..^Kept.Length] : Name(table);

    /// <summary>The field that names the object in each kind's tables.</summary>
    public static string KeyField(string kind) => kind switch { "frame" => "Frame", "area" => "Area", _ => "Joint" };

    /// <summary>SAP2000 26.3's auto hinge tables (Auto Hinge Assignment Data): Caltrans/idealized, ASCE 41-13 and 41-17.</summary>
    public static readonly string[] AutoHinges = ["Frame Hinge Assigns 03 - Auto Caltrans - Flexural Hinge", "Frame Hinge Assigns 10 - Auto ASCE 41-13 - Concrete Beam", "Frame Hinge Assigns 11 - Auto ASCE 41-13 - Concrete Column", "Frame Hinge Assigns 12 - Auto ASCE 41-13 - Steel Beam", "Frame Hinge Assigns 13 - Auto ASCE 41-13 - Steel Column", "Frame Hinge Assigns 14 - Auto ASCE 41-13 - Steel Brace", "Frame Hinge Assigns 17 - Auto ASCE 41-17 - Concrete Beam", "Frame Hinge Assigns 18 - Auto ASCE 41-17 - Concrete Column", "Frame Hinge Assigns 19 - Auto ASCE 41-17 - Steel Beam", "Frame Hinge Assigns 20 - Auto ASCE 41-17 - Steel Column", "Frame Hinge Assigns 21 - Auto ASCE 41-17 - Steel Brace"];

    /// <summary>Tables the Modeler's own model also carries (a coarser way): S2kReader keeps SAP2000's row on the object too,
    /// and S2kWriter writes that row in place of the one it makes from the model.</summary>
    public static readonly string[] AlsoNative = ["Joint Added Mass Assignments", "Joint Spring Assignments 1 - Uncoupled", "Frame Offset Along Length Assignments",
        "Frame Hinge Assigns 00 - Hinge Distribution Type", "Frame Hinge Assigns 02 - User Defined Properties", "Frame Hinge Assigns 09 - Hinge Overwrites",
        .. AutoHinges];
    /// <summary>Tables of which a joint has a row in one only: SAP2000 keeps one record of added mass a joint, and one of springs.</summary>
    public static readonly string[][] OneOf = [["Joint Added Mass Assignments", "Joint Added Mass By Weight Assignments", "Joint Added Mass By Volume Assignments"],
        ["Joint Spring Assignments 1 - Uncoupled", "Joint Spring Assignments 2 - Coupled"]];
    public static bool Has(string table) => Tables.ContainsKey(table);

    /// <summary>The table's name as the catalogue spells it.</summary>
    public static string Name(string table) => Tables.Keys.First(k => k.Equals(table, StringComparison.OrdinalIgnoreCase));
}
