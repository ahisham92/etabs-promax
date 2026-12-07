SAP2000 26.3 objects captures, part 3 (+ addendum), 2026-12-04 about 16:42-16:52 PC time (Cairo), Ahmed's PC, kN-m.
Base: part 1's 02a_foundation_properties.sdb (= capture2 base + the default "Isolated Footing" and "Combined Footing"
properties, nothing drawn), saved as 00_base3. Each step was saved (SAP2000 wrote the .$2k beside each .sdb);
"<step> diff.txt" lists, per table, the rows removed (-) and added (+) against the step before.

A. Isolated footing
- A0a/A0b: Define > Foundation Properties > Add New Foundation > Isolated Footing. Form "Isolated Footing Foundation
  Property": Name, Footing Material 4000Psi, Total Length Lx 4, Total Width Ly 4, Thickness T 1, Max Mesh Size 1,
  Soil Cover Sc 1, Layer Properties <Click to Modify (2 values)>. The "..." opens "Soil Layer Properties":
  columns Layer Thickness m / Ks kN/m3 / Shear Factor; defaults row 1: 2, 18000, 0.1; row 2: 2, 36000, 0.1;
  buttons Add Row, Delete Row, Quick Start..., OK, Cancel.
  The form has NO column size field (the column stub is generated, as in part 1: FOUND_RECT frame sections).
- A1: ISO3x2: Lx 3, Ly 2, T 0.6, layer 1 Ks 25000 (A1, A1b pictures). 01_properties: the .$2k does not change at all
  when properties are added (foundation property tables are not written), as part 1 found.
- A2 (02_isolated_iso3x2_B2): drawn at B2 (4,4). New shell section T0.6 (thickness 0.6), 16 areas, 30 area springs
  Stiffness=25000 compression-only (bottom + side faces), FOUND_RECT frames, link, joints. So Ks of layer 1 is used.
- A3 (03_isolated_default_A3): default "Isolated Footing" drawn at A3 (0,8): springs 18000.000000000004 (32 rows).

B. Strip (Combined Footing)
- B0a/B0b: "Combined Footing Foundation Property": Name, Material 4000Psi, Total Width Ly 4.5, Left Cantilever L1 2.5,
  Right Cantilever L2 2.5, Thickness 1, Max Mesh Size 1, Spacing S "Set at column points" (greyed), Soil Cover 1,
  Layer Properties (same defaults 2/18000/0.1 and 2/36000/0.1).
- B1: STRIP3: Ly 3, T 0.8 (layers left default).
- B2 (04_strip_A1_B1_B3): Draw Strip Foundation (box: Property, Intermediate Points Yes), clicks A1, B1, B3, Enter.
  New shell section T0.8, springs 18000.000000000004 (68 rows); see diff.

C. Developed elevation
- C0: Draw > Draw Developed Elevation Definition shows NO form on this PC (C0a): the right pane only switches to an
  X-Y plan with a cyan box. Clicks A1 then C1 show "Grid Point L=0." (C0b); Enter does nothing (C0c); a double-click
  opens "Named Displays and Views" (C0d, the same window as part 1's 03x). No name form ever appears.
- C1/C2/C3: no developed elevation got defined, so there was nothing to export; the saved .$2k files hold every
  MODEL DEFINITION table SAP2000 writes on save and none mentions a developed elevation.
- C4: View > Set 2D View offers only Y-Z / X-Z / X-Y planes (no developed elevation choice).
  (Part 2 found that Draw/Edit General Reference Line does create a developed view, "GRL1".)
- UI dumps were not made: UI Automation run inside SAP2000 failed (and risks blocking SAP2000).

D. Extrude along a path
- D1: Edit > Extrude > Extrude Points to Frames/Cables > Advanced > Define/Modify Path: rows (0,0,0), (0,0,3), (2,0,5),
  twist/skew 0, scale 1 (D1 picture). The path is remembered for the next extrude forms. It is not written to the .$2k.
- D2 (05_extrude_path_joint): joint 2 (0,0,3): frames 17 (2-123) and 18 (123-124), FSEC1; joints 123 (0,0,6),
  124 (2,0,8). The path points are offsets from the source joint.
- D3 (06_extrude_path_frame): frame B1 (2-4, z=3): areas 73 and 74 (ASEC1), joints 125 (4,0,6), 126 (6,0,8).
- D4 (07_extrude_path_area): area A1 (z=3): solids 1 and 2 (Solid1), SOLID EDGE CONSTRAINT Constrained=Yes.
  Both solids carry the SAME GUID in the .$2k.
