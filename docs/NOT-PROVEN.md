# What the Engine writes without a save of the program to compare

Ahmed 2026-12-23: things that wait for a save of ETABS are built from what we have, and kept apart from the proven ones.
Each item here is written into the program's own file from its other saves, its tables and its text files. The save says
so ("Not proven: ..."). An item leaves this list when a save of the program shows the same record.

| What | Built from | What a save would show |
| --- | --- | --- |
| A second frame on a column or brace, or on a beam drawn from its other end (import of a DXF line) | FP1: a second frame on beam B1 | The same import over a column, a brace and a beam from J to I |
| Section Designer: one concrete rectangle to be designed, or wider than deep | W11 (600 x 600, to be checked) and E1 | A 300 x 500 rectangle drawn with "Reinforcement to be Designed", and one 500 wide, 300 deep |
| Steel Connection Design preferences, all but Beam-Beam Partial Depth's bolt spacing (U2), the Design Code and the plate schedule's Horizontal depth (ETABS read both and kept them, NP02) | The record's own names, and the form's defaults against a file of ETABS's in inches | One changed value on each tab, OK, save (needs the steel connection licence) |
| Steel I, angle, pipe and concrete trapezoid sizes outside what ETABS was seen to make: models in metres or inches, very thin or small parts, an angle with two thicknesses, a trapezoid almost a rectangle | The rules that give ETABS's values in mm | The same sizes made in ETABS, their section properties. Shear areas can be 0.7% off, the torsion constant 1.6% |
| A steel I fillet radius ETABS was not seen to make | The 372 rolled sizes of SWEEP16: As2 within 1.2%, As3 within 0.04%, J within 1.1% | The same size and radius made in ETABS |

Still not written, because nothing we have shows where the file keeps them: the steel connection's Number of Bolt Column, Bolt Types, Hole Types, Anchor
Rod Material, Anchor Rod Heads and Nuts, the plate schedule's Default Mode and the Combinations; and Section Designer sections
drawn from other shapes than one concrete rectangle.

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
| Hyperstatic case with a scale other than 1, a section cut turned about Z, display colours, table sets | ETABS's records | One of each |

| A temperature with a gradient on a beam or column | ETABS's Frame temperature record: the number after the temperature, as a floor's | One beam with 20 at the top and 10 at the bottom |

Not written into SAFE 20.1's file: section sizes in a model not in inches, a steel I with two flanges and a fillet radius,
and the trapezoid torsion rule itself.

## SAFE forms built without a picture or a save

Ahmed 2026-12-23: the last 15 of SAFE 20.1's 127 forms are built from the best evidence, so OK works in every one, and are
**not checked against a picture of what they make**. They are not counted as identical (112 of 127 are). The evidence is
Ehab's pictures of the forms themselves, ETABS's form and table of the same thing, SAFE's own table fields, and CSI's public
SAFE help (docs.csiamerica.com, Slab Property Data, Quick Tendon Layout, Structural Geometry).

| Form | What the Engine does on OK | What is not known |
| --- | --- | --- |
| New Model: Flat Slab | The floor on the Model Datum story, columns below and above | Where SAFE puts the floor, drop panels and columns |
| New Model: Flat Slab, Add P/T (P/T Data ...) | Tendons in Layer A along X and Layer B along Y, banded over the grid lines or distributed, high over the inner grid lines and at mid depth at the edges; strands from the self load balancing ratio within the precompression limits | Its form was never pictured, nor SAFE's strand rule and defaults. "Add Partial Tendons if Needed" is greyed |
| New Model: Flat Slab with Perimeter Beams, Waffle Slab, Two Way or Ribbed Slab, Steel Deck | As the Flat Slab | The same |
| New Model: Single Footing, Combined Footing | One slab the edge distances about its load or loads, the first at the first grid crossing; an area spring with the Subgrade Modulus; the point loads with their size | Where SAFE puts the footing on the grid |
| New Model: Base Mat | A slab a bay to the edge distances outside the outer grid lines, one area spring, the typical loads at every crossing | The same; one slab or one a bay |
| Drop Panel and Column Capital Dimensions | Kept as ETABS 23.2's fields Column Drop Panel?, Automatic Drop Panel Column 2-Axis and 3-Axis, Column Drop Panel Slab Property, and Column Capital 2-Axis, 3-Axis and Height | The capital's field names; the .FDB record |
| Beam Design Property and Rebar Data | Bar materials and covers go into the section's rebar; the flange is kept as Flange Dimension Option, Flange Width, Slab Depth | The words of the second and third flange option; the .FDB record |
| Beam Design Overwrites | Kept as Concrete Slab Design Overwrites - Beam Based | The table's name and fields; the .FDB record |
| Floor Cracking Analysis Parameters | Kept as fields of the nonlinear static case | The fields' names; the .FDB record |
| Slab Property Data, Orthotropic | Effective thickness in local 1, local 2 and for twist, kept with the slab's row | The three labels as SAFE shows them, the fields; the .FDB record |
| Advanced Modeling Options | Kept as SAFE's own table Analysis Modeling Options | The .FDB record |
| Line Spring Property Data | Vertical is local 2 and Rotational is about local 1, both written into the .FDB | Which local axis SAFE calls Vertical; the nonlinear option's and elasto-plastic values' record |
| Frame and Shell Load Assignment - Temperature | A different top and bottom is their average with the gradient (top - bottom) / depth | The gradient's sign and record |

What the .FDB has no known record for stays with the Engine: in the .f2k, and in a file beside the .FDB
(`<name>.FDB.not-proven.json`, Core `SafeKept`), which opens with it again. Every save names these items and says to set
them in SAFE before relying on them. The .f2k tables of line springs and temperatures use the field names of SAFE's area
springs and ETABS's temperature tables; no .f2k of SAFE's with one is at hand.
