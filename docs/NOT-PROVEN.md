# What the Engine writes without a save of the program to compare

Ahmed 2026-12-23: things that wait for a save of ETABS are built from what we have, and kept apart from the proven ones.
Each item here is written into the program's own file from its other saves, its tables and its text files. The save says
so ("Not proven: ..."). An item leaves this list when a save of the program shows the same record.

| What | Built from | What a save would show |
| --- | --- | --- |
| A second frame on a column or brace, or on a beam drawn from its other end (import of a DXF line) | FP1: a second frame on beam B1 | The same import over a column, a brace and a beam from J to I |
| Section Designer: one concrete rectangle to be designed, or wider than deep | W11 (600 x 600, to be checked) and E1 | A 300 x 500 rectangle drawn with "Reinforcement to be Designed", and one 500 wide, 300 deep |
| Steel Connection Design preferences, all but Beam-Beam Partial Depth's bolt spacing (U2) | The record's own names, and the form's defaults against a file of ETABS's in inches | One changed value on each tab, OK, save (needs the steel connection licence) |
| Steel I, angle, pipe and concrete trapezoid sizes outside what ETABS was seen to make: models in metres or inches, very thin or small parts, an angle with two thicknesses, a trapezoid almost a rectangle | The rules that give ETABS's values in mm | The same sizes made in ETABS, their section properties. Shear areas can be 0.7% off, the torsion constant 1.6% |
| A steel I fillet radius ETABS was not seen to make | The 372 rolled sizes of SWEEP16: As2 within 1.2%, As3 within 0.04%, J within 1.1% | The same size and radius made in ETABS |
| Slab rebar (Draw > Draw Slab Rebar) in ETABS's .EDB, and in SAFE a spacing that does not divide the width or a file not in inches | SAFE 20.1's own slab rebar record (Ehab's six saves); ETABS 23.2's section 4 has the same twelve lists | One slab rebar drawn in ETABS Ultimate, saved |

Still not written, because nothing we have shows where the file keeps them: the steel connection's Bolt Types, Hole Types, Anchor
Rod Material, Anchor Rod Heads and Nuts, the plate schedule's Default Mode and the Combinations; and Section Designer sections
drawn from other shapes than one concrete rectangle.

Drawn and kept in the Engine only, while the model is open: line and quad strain gauges with their properties, slab panels and
support lines (Ahmed 2026-12-23). Their columns are ETABS 23.2's own tables'; the words of a gauge's Direction and Type, and the
forms' layout, are not. A save writes the rest and says these are not in the file. One save of ETABS Ultimate with one of each,
and pictures of their Properties of Object boxes, would place them.

Forms built without a picture of the program's own: SAP2000's Consider Collapse and a direct history's damping Specify As Period
Ratio (both go into the .s2k; where the .SDB keeps them is not known, so that save refuses them by name), and the
tendon Quick Start's Parabolic 2 to 4 and circular shapes; ETABS's At Angle(s) grid lines (length and label).
