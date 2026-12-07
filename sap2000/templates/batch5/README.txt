SAP2000 26.3 template captures, batch 5, Ahmed's PC, 2026-12-04 19:07-19:20 Cairo (PC operator thread).
New Model: Initialize from Default Settings, KN, m, C, United States. .sdb saved by API File.Save; .$2k = what SAP2000
wrote on that save. -form*.jpg = form before OK, -plan.jpg = 3D + plan after OK.

Underground Concrete (all else default):
U1 ug-holes-trucks (201 areas): Top Slab. The form opened with Number of Holes 2 (rows 0.2286/3.429, 0.9144, 0.3048 x
   0.3048, No); typed 1 + Update, row 1 X 1.8288 (Y 0.9144, 0.3048 x 0.3048 kept), Active Yes. Truck Load tab:
   defaults Number of Trucks 2, rows (0.9144, 0.9144) and (2.7432, 0.9144), size 0.508 x 0.254, Total Load 106.7573,
   Load 1, Active No; truck 1 Active Yes (the cell needs a double-click to show a Yes/No list).
   Patterns: SELF, TRAFFIC, COVSOIL, TRAFFIC-1 (19 TRAFFIC-1 joint loads).
U2 ug-haunch-openy (156 areas, 0 frames): 3-Sided Bridge, Opening Axis Y (list: X, Y), Haunch Size 0.3048.
   Defaults on that form (ug-3sided-defaults-form.jpg): Opening Axis X, 3.6576 / 1.8288 / 1.2192, spaces 12/6/4,
   Top Thickness 0.1524, Wall Thickness 0.1524, Haunch Size 0.
U3 ug-truck-load2 (72 areas): Top Slab (holes left at the form's 2 inactive rows), truck 1 Active Yes, Load 2.
   "Load" is the pattern number: the pattern is TRAFFIC-2 (patterns SELF, TRAFFIC, COVSOIL, TRAFFIC-2; 12 joint loads).
   Note 72 areas vs 201 in U1: with no active hole the slab stays at the 12 x 6 mesh.

Pipes and Plates: FROZE. File > New Model > Pipes and Plates opens "Plates and Pipes Templates" (ExtendedTemplates.exe).
   Define and Add works; but OK on the templates window with a component in the list freezes it (no repaint, 0 CPU, no
   model built; SAP2000 itself still answers the API). Tried twice (P1 pipe-straight-closed), also after Tools > "Set as
   Active API Instance (48008)"; same each time, waited > 3 min. So NO .sdb/.$2k for P1-P6 or the other categories.
   The first frozen helper was ended; the second is still on screen (pp-ok-froze.jpg).
   Captured instead, every type's default form (Define and Add, then Cancel), names as in the program:
   pp-category-list.jpg: Pipes, Tubes, Transitions, Rectangular Plates, Circular Plates, Connections.
   Pipes (pipes-type-list.jpg): Straight, Bent Sharply, Bent Arc, Unequal S Bend, Single U Bend.
     Straight: Name PipeStraight1, Close Ends No (list Yes/No), D 0.3, L 0.6, Pipe Thickness 0.01, Radial Meshes 24,
       Mesh Size Along Length 0.06. pipe-straight-closed-form.jpg = Close Ends Yes; -preview.jpg = preview with it.
     Bent Sharply: D 0.3, L1 0.9, L2 0.6, t 0.01, Angle T 45, 24, 0.06.  Bent Arc: D 0.3, L1 0.9, L2 0.6, t 0.01,
       Bend Radius R 0.6, Angle T 60, 24, 0.06.  Unequal S Bend: D 0.3, L1 0.6, L2 0.9, t 0.01, Radius R 0.6, 24, 0.06.
       Single U Bend: D 0.3, L1 0.9, L2 1.2, t 0.01, Radius R 0.6, 24, 0.09.
   Tubes: Straight (Width A 0.2, Height B 0.3, L 0.6, Tube Thickness 0.01, mesh length 0.06, section 0.04),
     Bent Sharply (A 0.2, B 0.3, L1 0.6, L2 0.9, t 0.01, Angle T 60, mesh section 0.04, length 0.06).
   Transitions: Pipe to Pipe (D1 0.3, D2 0.2, L1 0.3, L3 0.45, Joint Length L2 0.15, Thickness 0.01, 24, 0.03).
   Rectangular Plates: Without Hole (W 0.6, H 0.4, t 0.025, mesh W 0.04, H 0.04); With Rectangular Hole (Close Hole No,
     W 0.6, H 0.4, W1 0.3, H1 0.2, t 0.025, Meshes Outside Hole 2, 0.04, 0.04); With Circular Hole (Close Hole No,
     W 0.6, H 0.4, R 0.15, t 0.025, 2, 0.04, 0.04).
   Circular Plates: Without Hole (R 0.3, t 0.04, Max Mesh 0.06); With Rectangular Hole (R 0.4, hole W 0.2, H 0.2,
     t 0.01, 0.08); With Circular Hole (R1 0.3, R2 0.4, t 0.04, 0.06).
   Connections: Pipe and Rectangular Plate (Plate W 0.8, H 0.6, t 0.04, Pipe D 0.3, L 0.6, t 0.01, Angle 90, mesh 0.06);
     Pipe and Circular Plate (Plate R 0.3, t 0.04, D 0.3, L 0.3, t 0.01, Angle 90, 24, 0.03);
     Pipe with Two Pipe Branches (D1 0.3, L1 0.6, L2 0.6, t 0.01; D2 0.2, t 0.01, L3 0.4, L4 0.4, Angle 120; 24, 0.08).
   Read the jpgs for the exact labels (units shown as (m), (deg)).
