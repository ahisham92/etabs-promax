# SAP2000 26.3 foundations: what part 1 shows (SAP2000 objects thread, 2026-12-04)

## Isolated footing (02b; default property "Isolated Footing")
Property: 4000Psi, Lx 4, Ly 4, T 1, Max Mesh 1, Soil Cover Sc 1, Layer Properties (2 values, form not captured yet).
The Draw box offers only Property and Rotation about Global Z. It was clicked at joint 5, which is (4,4,0).

- Plane: Z = click Z - 0.5, which is -T/2 here. Is it -T/2 or something else? Part 3 A2 (T 0.6) will tell.
- Centre joint 17 is at (4,4,-0.5). Link 5 joins JointI = clicked joint 5 to JointJ = 17, with property FFIX-1:
  - Linear, all 6 DOF KE 1e11, Color Gray8Dark;
  - U2/U3 DJ=0;
  - it has a GUID.
- Spider frames 11-14 run from the centre to the 4 next mesh nodes (+/-1 in x and y). Each has:
  - section FOUND_RECT-1, Rectangular 0.5x0.5, 4000Psi, Red, with a concrete column row;
  - releases at J: P V2 T M2 M3 = Yes, V3 = No;
  - FRAME OFFSET ALONG LENGTH Type=User LengthI=0 LengthJ=0 RigidFactor=0.5;
  - AutoMesh Yes, NumSegments=6, MaxStaSpcg 0.5;
  - DesignProc From Material and Transfer=Yes.
- Mesh: 4x4 areas of 1 m, numbered 3-18 (by count) in columns of x, then y up.
  - Corners run counter-clockwise from the low x, low y corner.
  - Joints are numbered by first use: centre, then the 4 spider ends, then mesh corners in area order.
  - X values carry float32 noise (2.999999523...). Y values do not.
- Area section T1: Shell-Thin, thickness 1, Cyan, TimeDependent Auto. Area 4 is ASEC1, an unexplained quirk.
- Springs (AREA SPRING ASSIGNMENTS): Simple, Stiffness 18000.000000000004, "Compression Only", Dir1Type "Normal To Face", NormalDir Inward.
  - Face=Bottom on every area.
  - Edge faces 1-4 on the perimeter areas, wherever an edge is on the outline.
  - Face n is the edge from corner n to corner n+1.
- Groups: GroupName=None is defined. GROUPS 2 is header only for the isolated footing.
- FOUNDATION PROPERTY DEFINITIONS, FOUNDATION ASSEMBLIES 1 and 3 are written header-only. The footing's definition is not in the .$2k.

## Strip (02c; property "Combined Footing")
Property: Ly 4.5, L1 2.5, L2 2.5, T 1, Max Mesh 1, Spacing = "Set at column points", Sc 1.
The Draw box has Property and "Intermediate Points" Yes. It was clicked at (0,8) and (8,8), with no joints there.

- New joints 42 and 43 are made at the clicks (Z 0). Centres 44 and 45 are at Z -0.5.
- Links 6 and 7 are FFIX-1. Both have the same GUID.
- Lx = L1 + S + L2, from -2.5 to 10.5. Ly is centred: 5.75 to 10.25.
- Mesh in x: each cantilever is split into ceil(2.5/1) = 3 parts, the span into 8. In y: 6 parts of 0.75.
- Spider frames: 4 per column, to the next nodes. Section FOUND_RECT-2 is 1x1. The isolated footing's was 0.5x0.5, and the rule is unknown.
- T1 is reused, and its Color changed to Yellow.
- GROUPS 2: GroupName=None holds the spider frames and areas.
