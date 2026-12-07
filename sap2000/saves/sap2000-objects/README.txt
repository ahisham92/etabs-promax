SAP2000 26.3 objects captures, part 2 (2026-12-04 ~14:05-14:15 Cairo, Ahmed's PC, kN-m).
Items 1 to 3 (Quick Draw Link, Isolated/Strip Foundation, Developed Elevation) were captured earlier by the
SAP2000 objects thread itself; they are on the PC in Downloads\New folder (9)\cpm-sap-capture2\ (pictures, .$2k and
"diff.txt" files). Ask if you want them copied here.
Model: capture2's 03b_developed_elevation.sdb copied and saved as 04_base (2x2 grid of 4 m bays, columns C1-C4 3 m,
beams B1-B4, shells A1 (z=3) and A2 (z=4), parallel frames F1 (8,0,0)-(8,4,0) and F2 (9,0,0)-(9,4,0), foundations, LIN1).
Each step is saved; "<step> diff.txt" = diff of its .$2k against the step before (first line of the $2k dropped).

4. Draw Reference Point: GREYED in the Draw menu in the plan view (X-Y Plane @ Z=0), the developed elevation view and
   the GRL1 view (04a). Draw/Edit General Reference Line: form "General Reference Lines" (04b): Gen Ref Lines list,
   buttons Add New Gen Ref Line Name / Change Gen Ref Line Name / Delete Gen Ref Line, OK, Cancel. Typed GRL1 + Add ->
   OK button becomes "Draw" (04c). Draw -> floating box "Draw General Reference Line Plan Projection" (04d): Gen Ref Line
   Name GRL1, Ref Line Coord Sys GLOBAL, Color (magenta), Curve Discretization Parameters for Drawing: Maximum Segment
   Length 3., Maximum Subtended Angle 5.; Display Control: Show Plan (ticked, greyed); Visible (ticked); OK, Cancel.
   Clicked A1 then B1 in plan (04e), OK -> box becomes "Edit General Reference Line" (04f) with Show Plan and Show
   Developed Elevation both ticked, and a new view "GRL1" opens on the right; OK (04g).
   Tables added (04_reference_line diff.txt): GENERAL REFERENCE LINE 01 - GENERAL (GRLName, CoordSys, DiscLength=3,
   DiscAngle=5, Color=Magenta, Visible), 02 - PLAN POINTS (X, Y, CurveType=None x2), 03 - ELEVATION POINTS (S, Z, CurveType).
5. Draw > Snap to (05a): Points and Grid Intersections, Ends and Midpoints, Intersections, Perpendicular Projections,
   Lines and Edges, Fine Grid. The submenu shows no tick marks; on the left snap toolbar only "Points and Grid
   Intersections" is pressed. New Labels (05b): "New Label Initialization", rows Joint, Frame/Cable, Area, Solid, Link;
   columns Prefix (blank), Next Number (1), Increment (1); OK, Cancel.
6. Edit > Extrude submenu (06a/06i/06n/07a/07d) holds: Extrude Points to Frames/Cables..., Extrude Lines to Areas...,
   Convert Lines To Areas, Extrude Areas to Solids..., Convert Areas To Solids, Add Solids between Areas...,
   Add Areas between Lines. Each is enabled only for its selection type.
   - Extrude Points to Frames/Cables -> form "Extrude Points to Lines" (06b-06h). Linear: Property For Added Objects
     (+, list None/FSEC1/FOUND_RECT-1/FOUND_RECT-2, default FSEC1), Increment Data dx 0., dy 3., dz 0., Number 2.
     Radial: Rotate About Axis X(default)/Y/Z, Rotate About Point Point Y 0., Point Z 0., Increment Data Angle 10.,
     Number 9, Total Rise (X) 0. Advanced: Define/Modify Path... (OK greyed until a path). Define Extrusion Path form:
     Edit menu (Cut, Copy, Paste, Delete, Select All, Interpolate Range); table No., X, Y, Z, Twist about 1, Skew about 2,
     Skew about 3, Scale 2, Scale 3; Add New Row; Quick Paths: Type of Quick Path (Straight Line, 3D Circular Arc
     (center given), 3D Circular Arc (3rd point given), Bezier Curve, B Splines, From General Ref Line), Start 0 0 0,
     End 6. 3. 0, Number of Divisions 20, Insert; 3D View of Quick Paths with 3d/xy/xz/yz.
     Run with defaults on joint 1 (0,0,0): frames 1 (1-149) and 2 (149-150), FSEC1, new joints 149 (0,3,0), 150 (0,6,0).
   - Extrude Lines to Areas (06j-06m): same three tabs, property list None/ASEC1/T1 (default ASEC1), plus "Delete Source
     Objects" (unticked). Run on B1 (2-4): areas 1 and 2 (ASEC1), joints 151-154 at y=3 and y=6, z=3.
   - Extrude Areas to Solids (06o-06s): property list Solid1 only (default Solid1); Direction of Extrusion: Normal to
     Area Surface / User Defined (default User Defined, dx 0., dy 3., dz 0., Number 2). Normal shows +3 Dir Thickness
     0.125, +3 Dir Number 1, -3 Dir Thickness 0.125, -3 Dir Number 1. Radial/Advanced as above; Delete Source Objects.
     RESULT: with defaults it created NOTHING and showed no message, three times (A1 selected by the API, A1 again, and an
     area clicked in the plan view). 06_extrude_areas and 06b_extrude_areas_retry have no diff.
7. Convert Lines To Areas: no form. On F1 alone, and on the closed loop B1-B4, nothing changed; it only cleared the
   selection (no message).
   Convert Areas To Solids: no form, no property question. Area 2 (ASEC1) was deleted and replaced by 2 solids (4, 5),
   property Solid1, through the thickness: z 2.9-3.0 and 3.0-3.1 (thickness 0.2 split in two at the mid-surface);
   SOLID EDGE CONSTRAINT ASSIGNMENTS Constrained=Yes; SOLID PROPERTY ASSIGNMENTS SolidProp=Solid1.
   Add Solids between Areas (A1 z=3, A2 z=4): form "Area to Area Extrusion" (07c): Number of Subdivisions Along
   Direction 1/2/3 = 2/2/2, Make Best Shape (unticked), Regular Shape (Block) (unticked); Normal Direction (greyed
   unless Regular Shape is ticked) with radio labels "XY", "XZ", "XZ" (sic, the 3rd label also reads XZ; default the 3rd).
   Defaults -> 8 solids (6-13) in a 2x2x2 block between A1 and A2, property Solid1 (see diff).
   Add Areas between Lines (F1, F2): form "Line To Line Extrusion" (07e): Property For Added Area Object (+, None/ASEC1/T1,
   default ASEC1), Sorting Direction X / Y(default) / Z; OK, Cancel. Defaults -> area 103 (ASEC1) joints 13-14-16-15.
Files: pictures *.jpg; <step>.$2k; "<step> diff.txt".
