SAP2000 26.3 Underground Concrete hole captures, batch 4, Ahmed's PC, 2026-12-04 18:21-18:26 Cairo.
Each: File > New Model (kN, m, C; United States materials) > Underground Concrete, Top Slab unless said, every other
value left at its default, Number of Holes typed 1 + Update, then only the listed cells, Active = Yes, OK.
Defaults: Length X 3.6576, Width Y 1.8288, Top Thickness 0.1524, Spaces X 12, Spaces Y 6; the hole row after Update is
Rectangular, X 0.2286, Y 0.9144, size 0.3048 x 0.3048, Active No.
Files: <id>.sdb saved by API File.Save, and <id>.$2k = the text SAP2000 writes on that save (48 tables incl.
AREA LOADS - UNIFORM, JOINT COORDINATES, CONNECTIVITY - AREA; same table set as batch3's .s2k exports plus
"AUTO WAVE 3 - WAVE CHARACTERISTICS - GENERAL"; table order differs from an export). <id>-form.jpg = form before OK,
<id>-plan.jpg = 3D + plan (X-Y) after OK. Area objects counted after OK in brackets.
 1 hole-c1      X 1.8288 Y 0.9144, 0.3048 x 0.3048                      (201 areas)
 2 hole-c2      X 1.8288 Y 0.9144, 0.6096 x 0.6096                      (303)
 3 hole-c3      X 1.8288 Y 0.9144, 0.6096 x 0.3048                      (230)
 4 hole-ongrid  X 1.6764 Y 0.762, 0.3048 x 0.3048                       (241)
 5 hole-odd     X 1.0 Y 0.5, 0.2 x 0.3  -> SAP2000 refined the WHOLE slab mesh (594)
 6 hole-coarse  Spaces X 6, Spaces Y 3, hole as 1                       (124)
 7 hole-long    Length X 7.3152, hole as 1                              (190)
 8 hole-circ1   Circular, X 1.8288 Y 0.9144, X size 0.3048 (Y size cell stays 0.3048)  (145)
 9 hole-circ2   Circular, X 1.8288 Y 0.9144, 0.6096 x 0.6096            (268)
10 hole-section Top Section (defaults: Height Z 1.2192, Spaces Z 4, Wall Thickness 0.1524), hole as 1 (424)
Type list: Rectangular, Circular (hole-type-list.jpg).
Hole Data box shown on: Top Slab, Bottom Slab, Top Section, Bottom Section. NOT on Riser or 3-Sided Bridge
(types-*.jpg). No step froze SAP2000.
