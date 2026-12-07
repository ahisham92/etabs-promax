# ETABS 23.2 captures for the ETABS objects thread (2026-12-04, Ahmed's PC)

All from scratch copies in `Downloads\New folder (9)\etabs-capture\` (pcq_*.EDB). Exports are ETABS's own File > Export > ETABS .e2k (it always asks Consistent Units: mm, N, C).

## 1. Draw > Draw Wall Stacks (Plan, Elev, 3D)...
- `wall-stacks/NN-*.jpg`: the New Wall Stack form, Layout Data tab, for every shape button (19 buttons: 7 + 7 + 5 after scrolling). Two shapes have a long list, so they have a -top and -bottom picture.
- Button order and the Name default shown in the form: 1 Straight Wall, 2 Wall with End Zones, 3 Straight Wall with Opening (form says "Straight Wall with Ope..."; the name field is cut), 4 C-Shaped Wall, 5 C-Shape Wall With Lip(s), 6 C-Shaped with Middle..., 7 L-Shaped Wall, 8 I-Shaped Wall, 9 E-shaped Wall, 10 F-Shaped Wall, 11 Single Cell Wall, 12 Multi Cell Wall (Core Height LY, Core Width Lx, Number of Cores N=2, Uniform Width Yes), 13 Multi Cell Wall (2 rows: Core Width Lx, Length LY1, LY2, N, Uniform Width), 14 Double Cell Wall Type..., 15 Double Cell Wall T... (4 openings H1-H4, W1-W4), 16 Double C-shaped Wall, 17 C-Shaped Wall Zones, 18 C-Shaped Wall Zo... (closed, 4 corners), 19 General Wall Section (opens a separate "Custom Wall Section" editor with a drawing grid; rows only Name, Mirror About 2, Mirror About 3 - not placed).
  Every dimension field name and default is in the picture (units m for lengths, mm for thicknesses). Every shape ends with Mirror About 2 = No, Mirror About 3 = No.
- After OK, Properties of Object shows: Angle, deg = 0; Top Story = Story2; Bottom Story = Story1 (`wall-stacks/00-properties-of-object-after-ok.jpg`). Clicking places the stack centred (local origin) on the click point.
- Placement (base model ws_base: grid A-D x 0/10/20/30 m, 1-4 y 0/10/20/30 m, Story1 and Story2 3 m each): shapes 1-16 at A1, B1, C1, D1, A2, B2, C2, D2, A3, B3, C3, D3, A4, B4, C4, D4 in that order (`pcq_wallstacks-16stacks.e2k`); shapes 17-18 at A1 and B1 of a second copy (`pcq_wallstacks2-2stacks.e2k`).
- `stacks-1-16-e2k-lines.txt` and `stacks-17-18-e2k-lines.txt`: per stack, its GROUPS lines, AREA CONNECTIVITIES, the POINT COORDINATES it uses, AREA ASSIGNS and POINT ASSIGNS, with the click point.
- What ETABS writes: each stack becomes a group "WallstackN" (not the shape name) holding PANEL areas on both stories; each thickness gets its own wall property (Wall5 300, Wall6 600, Wall7 450, named by ETABS); every stack gets its own pier label (P2, P3, ...); openings make extra panels between Z offsets (e.g. POINT "9" 19125 0 1050) - see stack 3; base points get RESTRAINT "UX UY UZ".

## 2. Draw > Auto Draw Cladding...
- `cladding/01-cladding-options-form.jpg`: Cladding Options = Use Floors (default) / Use Beams / Use Columns, tick "Use Selected Objects only" (off), OK, Cancel.
- Input model `cladding/in/pcq_clad_base.e2k`: F1 0..6000 x 0..6000 and F2 6000..12000 x 0..6000 on Story1 and Story2, columns at the 6 corners, 7 beams.
- `out_clad_floors.e2k`, `out_clad_beams.e2k`, `out_clad_columns.e2k` (one fresh copy each).
- Use Floors and Use Beams give the SAME result: 6 areas A1..A6 along the outer edges only (5-4, 4-1, 1-2, 2-3, 3-6, 6-5), type `AREA ... AREA 4 "5" "5" "4" "4" 1 0 0 1`, on Story1 and Story2, `SECTION "None"`, CARDINALPOINT "MIDDLE", one group per panel "Cladding -A1" ... "Cladding -A6".
- Use Columns: 4 areas only, round the outer column hull (4-1, 1-3, 3-6, 6-4; the middle columns 2 and 5 are skipped), same assigns, and NO groups.

## 3. Draw > Draw Floor/Wall Objects > Quick Draw Area Around Point (Plan)
- Properties of Object rows: Shape of Object = Rectangular (choices Rectangular, Circular); Property = Slab1 (choices None, Opening, Slab1 - Plank1 is not offered); Local Axis = 0; X Dimension, mm = 1000; Y Dimension, mm = 1000; Trim at Slab Edges? = Yes (Yes, No). Circular rows: Shape, Property, Local Axis, Diameter, mm = 1000 (no Trim row). Values reset to 1000/0 when the model is reopened.
- X 2000, Y 1000, clicked at exactly (3000, 3000), One Story mode, Story2 view:
  - axis 0 (`pcq_quickarea0.e2k`): POINT 7 2000 2500, 8 4000 2500, 9 4000 3500, 10 2000 3500; `AREA "F3" FLOOR 4 "7" "8" "9" "10" 0 0 0 0`; `AREAASSIGN "F3" "Story2" SECTION "Slab1" OBJMESHTYPE "DEFAULT" ADDRESTRAINT "No" CARDINALPOINT "TOP" TRANSFORMSTIFFNESSFOROFFSETS "No"` (note TOP, while drawn floors from the .e2k have MIDDLE).
  - axis 30 (`pcq_quickarea30.e2k`): SAME points (the rectangle is NOT rotated); only the assign gains `ANG 30`.

## 4. Edit > Edit Links > Divide Links...
Not in ETABS 23.2. Edit > Edit Links is greyed with no link; with a link selected its only item is "Reverse Link Connectivity" (`misc/edit-links-submenu-with-link-selected.jpg`).

## 5. Draw Beam/Column/Brace, Properties of Object
Rows: Type of Line = Frame; Property = A-LatBm; Moment Releases = Continuous; Plan Offset Normal, mm = 0; Line Drawing Type = Straight Line; Drawing Control Type = None <space bar>.
Line Drawing Type choices, in order: Arc (3 Points), Arc (Center & 2 Points), Bezier, Multilinear, Spline, Straight Line (`misc/line-drawing-type-dropdown.jpg`).
