# What the Engine writes without a save of the program to compare

Ahmed 2026-12-23: things that wait for a save of ETABS are built from what we have, and kept apart from the proven ones.
Each item here is written into the program's own file from its other saves, its tables and its text files. The save says
so ("Not proven: ..."). An item leaves this list when a save of the program shows the same record.

| What | Built from | What a save would show |
| --- | --- | --- |
| Section Designer: one concrete rectangle to be designed, or wider than deep | W11 (600 x 600, to be checked) and E1; ETABS opened both, read our properties and saved them unchanged (NP01) | A 300 x 500 rectangle drawn with "Reinforcement to be Designed", and one 500 wide, 300 deep |
| Steel Connection Design preferences, all but Beam-Beam Partial Depth's bolt spacing (U2), the Design Code and the plate schedule's Horizontal depth (ETABS read both and kept them, NP02) | The record's own names, and the form's defaults against a file of ETABS's in inches | One changed value on each tab, OK, save (needs the steel connection licence) |
| Steel I, angle, pipe and concrete trapezoid sizes ETABS was not seen to make: any in inches or a new one in metres; in mm very thin or small parts, or a trapezoid almost a rectangle or very wide | The rules that give ETABS's values in mm | The same sizes made in ETABS, their section properties. Shear areas can be 0.7% off (5% on a trapezoid whose bottom is a hair wider than its top), the torsion constant 1.9% |
| A steel I fillet radius ETABS was not seen to make | 456 sizes of SWEEP16 and SWEEP17: As2 within 1.2%, As3 within 1.7%, J within 1.3% (8% at a radius of 3 mm or less) | The same size and radius made in ETABS |

Still not written, because nothing we have shows where the file keeps them: the steel connection's Number of Bolt Column, Bolt Types, Hole Types, Anchor
Rod Material, Anchor Rod Heads and Nuts, the plate schedule's Default Mode and the Combinations; and Section Designer sections
drawn from other shapes than one concrete rectangle.

Proven since (2026-12-23, ETABS 23.2 on Ahmed's PC):
- Angles with two thicknesses: 308 of 308 sizes are ETABS's own.
- 159 trapezoids almost a rectangle or very wide, 84 fillet radii and 12 small angles: ETABS's own values are in the list.
- A second frame on a column, a brace or a reversed beam: ETABS opens it without a message. It drops a second frame on one line when it
  opens and saves the file again, also in FP1, a file it wrote itself, so the save says that.
- The connection's Design Code and the plate schedule's Horizontal depth: ETABS read ours and kept them.
