# What the Engine writes without a save of the program to compare

Ahmed 2026-12-23: things that wait for a save of ETABS are built from what we have, and kept apart from the proven ones.
Each item here is written into the program's own file from its other saves, its tables and its text files. The save says
so ("Not proven: ..."). An item leaves this list when a save of the program shows the same record.

| What | Built from | What a save would show |
| --- | --- | --- |
| Section Designer: one concrete rectangle to be designed, or wider than deep | W11 (600 x 600, to be checked) and E1; ETABS opened both, read our properties and saved them unchanged (NP01) | A 300 x 500 rectangle drawn with "Reinforcement to be Designed", and one 500 wide, 300 deep |
| Section Designer: any number of concrete rectangles, polygons, steel I sections, angles and pipes, arcs, single bars, rectangles of bars by their number, and reference points, lines and circles, in a concrete or a steel section | The records of E9, V03, V03b, SD2 and a real model. On E9's own mixed section our area, inertias and plastic moduli are ETABS's to 1 in 1,000,000, the torsion constant to 0.02%, the shear areas to 0.5% and 3%. Where shapes lie on each other the steel is counted in place of the concrete, which E9 does not show | NP04.EDB opened and saved |
| Steel Connection Design preferences, all but Beam-Beam Partial Depth's bolt spacing (U2), the Design Code and the plate schedule's Horizontal depth (ETABS read both and kept them, NP02) | The record's own names, and the form's defaults against a file of ETABS's in inches | One changed value on each tab, OK, save (needs the steel connection licence) |
| Steel I, angle, pipe and concrete trapezoid sizes ETABS was not seen to make: any in inches or a new one in metres; in mm very thin or small parts, or a trapezoid almost a rectangle or very wide | The rules that give ETABS's values in mm | The same sizes made in ETABS, their section properties. Shear areas can be 0.7% off (5% on a trapezoid whose bottom is a hair wider than its top), the torsion constant 1.9% |
| A steel I fillet radius ETABS was not seen to make | 456 sizes of SWEEP16 and SWEEP17: As2 within 1.2%, As3 within 1.7%, J within 1.3% (8% at a radius of 3 mm or less) | The same size and radius made in ETABS |

Still not written, because nothing we have shows where the file keeps them: the steel connection's Number of Bolt Column, Bolt Types, Hole Types, Anchor
Rod Material, Anchor Rod Heads and Nuts, the plate schedule's Default Mode and the Combinations; and these
Section Designer shapes: concrete circle, tee, L, box, pipe, cross, straight wall and sector, steel channel, tee, tube, plate and rod,
line, circle and arc of bars, any shape turned (ROT) or with bars of its own, and the composite column and Other design types. One
save (SDALL.e2k opened in ETABS and saved) shows all of these.

Proven since (2026-12-23, ETABS 23.2 on Ahmed's PC):
- Angles with two thicknesses: 308 of 308 sizes are ETABS's own.
- 1,152 more metre sizes (1,080 steel I, 72 trapezoids): ETABS's own values are in the list (SWEEP18). Six trapezoids 600 wide at the
  top and 200 at the bottom are not: their plastic axis was not read.
- 1,991 more steel I sizes and 246 of 252 trapezoids in mm: the rules give ETABS's own values. The other six trapezoids' are in the list.
- 159 trapezoids almost a rectangle or very wide, 84 fillet radii and 12 small angles: ETABS's own values are in the list.
- A second frame on a column, a brace or a reversed beam: ETABS opens the file (NP01). It drops a second frame on one line when it
  opens and saves the file again, also in FP1, a file it wrote itself, so the save says that.
- The connection's Design Code and the plate schedule's Horizontal depth: ETABS read ours and kept them.

## SAFE 20.1's own file (.FDB)

SAFE was only ever seen saving the changes in Ehab's files (branch `ehab/safe20-own-saves`). These are written from the
nearest record: ETABS's save of the same thing where it keeps the same record, SAFE's own table or .f2k otherwise. They are
built one after another in one file by `Safe20UnprovenTests` (set `CPM_SAFE_UNPROVEN_OUT` to keep it), for someone with SAFE
20.1 to open once.

| What | Built from | What a save would show |
| --- | --- | --- |
| Frames: added mass, partial fixity, insertion point, end offsets, output stations, line spring | ETABS's Frame record, whose fields SAFE keeps 8 places earlier from field 127 on | One beam with each, set in SAFE |
| A brace, a column drawn between two points, a column above another one, a beam's end moved to another joint, a sloping wall deleted | ETABS's saves (R41, M03, S02) | The same drawn in SAFE |
| Column sections: bar sizes | ETABS's column bar record | A column section with other longitudinal and tie bars |
| A story added | ETABS's S01 and S02 | A second story in a SAFE model |
| Floors: three corners, a corner moved, reversed, made an opening | Floors of 4 to 49 corners in SAFE files; ETABS's G03, E5, FS17 | A triangle, Reshape, Reverse (if SAFE has it) and Opening on one floor |
| A second uniform load of one pattern on a floor, a temperature gradient | ETABS's load records | Both on one floor |
| A null line and its slab line release | ETABS's R27 to R29 | One drawn in SAFE |
| Punching: Stud Rails, the Radial pattern, Edge 2 to 4 and Corner 2 to 4 | ETABS 20.0 and 23.2 (P5, U2c), the same PunchOpenings record; the places counted on from Ehab's Edge 1 and Corner 1 | `punch-reinf-2`, `punch-edge-3`, `punch-corner-3` |
| Slab design preferences other than phi shear, Clear Cover Top and the code | The same record's fields in the order of SAFE's table | `slab-pref-2`: Clear Cover Bottom |
| Design strips: None, Column or Middle where the strips crossing are not all marked, another rebar material, a column beside the strip's line | Ehab's strips | A strip crossing two unmarked ones, made Column |
| Tendons: another slab depth or place, no jacking, layer Other | `tendon-new` and `tendon-layer-b` | A tendon in a slab that is not 10 in deep |
| A trapezoid of a size SAFE was not seen to make | ETABS's torsion rule; SAFE's own constant was 1.3%, 4.1% and 1.0% more on its three saves, by a rule not found | Two more sizes |
| Steel I, trapezoid and circle in a model that is not in inches; a steel I with very thin parts | The rules of Ehab's saves, which hold a section's proportions only: the same numbers typed in kN and m give his values | One of each in a metric SAFE model |
| Slab rebar drawn in a model that is not in inches | Ehab's slab rebar saves, SAFE's 12 in default spacing turned into the file's unit | One drawn in a metric SAFE model |
| A steel I with two different flanges and a fillet | `sec-steel-i-2` and `sec-steel-i-fillet` together | The same made in SAFE |
| Hyperstatic case with a scale other than 1, a section cut turned about Z, display colours, table sets | ETABS's records | One of each |

Not known: SAFE's rule for a trapezoid's torsion constant.

SAFE 22.7's own file takes far fewer changes than SAFE 20.1's: on a real metric model 38 of 99 commands (2026-12-23).
