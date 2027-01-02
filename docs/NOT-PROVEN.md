# What the Engine writes without a save of the program to compare

Ahmed 2026-12-23: things that wait for a save of ETABS are built from what we have, and kept apart from the proven ones.
Each item here is written into the program's own file from its other saves, its tables and its text files. The save says
so ("Not proven: ..."). An item leaves this list when a save of the program shows the same record.

## Section Designer's Moment-Curvature Curve

Ahmed 2026-12-31: the Engine works the curve out itself, "Yes, once it equals ETABS". It equals ETABS 23.2's tables on seven concrete sections, sixteen tables
(two squares, one with bars at three corners only, one round; angles 0, 30, 90, 120 and 180; axial force 0 and -1000 kN): most points within 0.1 kN-m, the farthest 1.6 of 176, but for the last points named below.

| What | Built from | What would prove it |
| --- | --- | --- |
| The curve's last point, where the bars break: ETABS halves its last step up to three times, or stops, when its own search finds no balance. The Engine does the same by its own search, which can end elsewhere: of eleven curves two differ in their last point (C9: 201 against 85 kN-m at P 0, 22 against 14 at P -1000) | ETABS's tables of C1 to C10 | Nothing asked: it is how ETABS's own search ends |
| ETABS takes half a step at a point in the middle where its search fails (one point in C7, C9 and C10, two in C10); the Engine takes the whole step, a point of the same curve | The same tables | Nothing asked |
| A steel shape other than the I in the concrete, and the strand or the parabola as a material's curve: the form says it is not compared. A channel, tee, angle, tube, pipe or arc is taken as its plates, each as the I's are, and the concrete inside a tube or pipe counts (2027-01-01, from knowledge). (Proven 2027-01-01, C7, C9, C10: a steel I in the concrete, a user curve, Park's rebar; a section without bars has no curve, C8) | The rules of the steel I | One table with a steel tube or channel |

## ETABS: Modify Undeformed Geometry and a wall hinge's own bars

Joints, columns and beams are as ETABS 23.2 saves them (forms-054 MG0 to MG3), and a wall's bars as in WH0 to WH4, 2027-01-02.

| What | Built from | What would prove it |
| --- | --- | --- |
| Modify Undeformed Geometry with openings, curved beams, areas moved up or down and walls leaning out of their plane (a floor in plan, a wall along itself and a link are ETABS's own, UG1) | The same rules as for the floor, the wall and the link; a model of 139 areas and 3 links changed and put back has its own numbers again | The form's OK on a model with an opening and a wall across the movement, saved |
| Where a joint gets a plan point of its own (0.1 mm) and a column counts as sloping (1 mm); ETABS did neither at 0.045 mm and 0.6 mm, both at 0.37 mm and 1.5 mm. Largest displacement along Y or Z alone (X is ETABS's own, UG1); original geometry put back after a mode shape | The saves on either side; the form's order | The same form with those values |
| A wall hinge's specified bars: with a clear cover other than the form's 40 mm the bending bars go in by it too (ETABS's WH2 left them at 40); a spandrel's middle zone and lower ties at the form's own 300 and 150 mm, and its bottom bars with the area of their own size (ETABS's WH5 has 490.9 mm2, that of a 25, beside a 26) | WH2 and WH5 | The form opened again in ETABS after another cover, and another bar size |
| A spandrel's top and bottom bars in the .e2k: ETABS writes the spacing it worked out under the cover's word, so the same number is written and the cover found back from it | WH5's .e2k | ETABS importing its own .e2k of WH5: which cover its form shows |

## ETABS 24: nothing here has run in ETABS 24 yet

Ahmed 2026-12-31: "I don't have etabs 24 but supposedly he already have its code act accordingly please". Built from what Yousef saw in ETABS 24.0.0 and
from his 17 text files of it, which the Engine opens and writes back.

| What | Built from | What would prove it |
| --- | --- | --- |
| An .EDB of ETABS 24 (file format 23.33) opened by the Engine: read by ETABS 23.2's records, a record with a newer number by the newest known one, and only when the whole file fits byte for byte. It is read only, and a changed model is saved as its .e2k | Four real 23.2 files with their version and 219 record numbers raised: the same model each time | One .EDB saved by ETABS 24 with its .e2k |
| The plug-in, Run and results in ETABS 24: its API reached as 23.2's is; the window started on .NET 10 when the API file asks for it | What Yousef's program does with ETABS 24.0.0; the tests of CSI ProMax run on .NET 10 | Help > Run modelling field test in ETABS 24 |
| After edited tables go into ETABS 24: level members it turned round are turned back, its repeated "Auto1" load case is taken off, and an import with no log is a failed one | Yousef's program does the same after each import | The same field test |
| SAP2000 27 and SAFE 23.3 and 24: their files are tried the same way; their text files and API as the version before | No file or test of either | One file of each with its text file |

## The other versions

| What | Built from | What a save would show |
| --- | --- | --- |
| Section Designer: an L of another size than the fifteen of SDALL, SDBAR and SDN and the 220 drawn on 2027-01-02, and the torsion constant of a turned steel shape. (Proven by SDN, 24 sections ETABS made from its text beside ours, 2026-12-31: a polygon's bars by number, drawn either way round and with bare sides, a wall's by number, bars at the ends of a line or an arc, the Other design type.) ETABS 23.2 takes no concrete L from its own table (F15) | A steel I turned 15 and 45 degrees and a polygon with bars along one side by their spacing are ETABS's own (F15, 2026-12-31): area, inertias, moduli and shear areas the same to nine figures. The torsion constant is ETABS's own mesh's: since 2027-01-01 ours is its own for a plate at 30 degrees and a steel I at 15 (ten digits), within 0.0002% for an angle and a channel at 30, 0.004% for an I at 20, 0.005% at 45, 0.013% at 60 and for a tee at 30, 0.03% under for an I at 5 and 0.3% at 10 degrees (SDTURN). Polygons, turned concrete shapes, boxes, tubes, round shapes, several shapes together and steel in concrete are ETABS's own to the last digits (SDALL, SDBAR), but a rectangle at 45 degrees 0.004%, a tee at 30 0.005%, a sector 0.03% and pipes within 0.007%. A Run has ETABS work it out again. That of three Ls in fifteen is a fifth less than the rule gives, and no reason was found: those three sizes are written as ETABS has them | How ETABS joins mesh lines that fall within about a hundredth of an element, and for which Ls it leaves a column out (30 more sizes seen in SDTURN: 16 without it, 14 with) |
| Steel Connection Design preferences: the rows no save changed, of the lists beside the ones that did (the 11 rows of F16, 2026-12-31, the bolt sizes of F08 and Beam-Beam Partial Depth are proven: gap, spacing, weld and plate of Beam-Column Shear Major Axis; plate, offset a, clearance c and weld of Column-Footing; 13 rows of Beam-Beam Partial Depth, Leh of Shear Major Axis and the plate of Column-Footing are read from CONN1, 2027-01-02, as its form shows them, and the lists and the metric weld thickness are as pictured). The coping depths dct and dcb are grey in ETABS's form, so nobody changes them there | The three kinds of list keep each row at one place counted from the list's name, and every row changed stood there | Nothing asked: one more row only if it comes out wrong |
| File > Import > .DXF File: a floor plan's Tendon Layouts, which ETABS 23.2 left out of F14 without a word, its layer ticked: the Engine brings them, with Tendon Data asked for (its joints, columns, beams, floors, openings and strips of both layers are as ETABS's own import, F11 and F14 of 2026-12-31, but for a floor over one that is there: ETABS has two on one place, the Engine gives that one the plan's property; every strip is 1500 mm each side, whatever the widths' layer has, as ETABS makes it) | The Draw menu's own objects. Of a tendon a drawing has the plan only, so Tendon Data asks for the rest once, for all of them | None: ETABS brings no tendons, so there is nothing to compare |
| Steel I, angle, pipe and concrete trapezoid sizes other than those ETABS was seen to make: a trapezoid almost a rectangle, or with one side over 10 times the other, and very thin or small parts. Shear areas are ETABS's own on all 23 sizes made for this (2026-12-31), also where the bottom is a hair wider than the top; still close only: the torsion constant of an almost rectangle that stands upright, its slope under about 0.7 of an element (up to 0.43%, and 2.4% for 600 x 150 / 151.5; the low wide ones are ETABS's own since 2027-01-01) and the shear area where a web is almost as wide as its flange (up to 0.7%) | The rules that give ETABS's values in mm. The Engine's Run has ETABS work out these sizes itself before the analysis, so the forces and the design are ETABS's own | Nothing for the Run. A file opened in ETABS by hand holds the close values until ETABS works its sections out |
| SAFE 22.7: the old results cleared when a model that was run is changed (cases and combinations marked not run, the run's own ~LLRF pattern and case taken off) | ETABS 23.2's two pairs of one model run and then unlocked; two unlocked SAFE 22.7 files keep ~LLRF and the marks | One SAFE 22.7 model saved after its run, then unlocked and saved again |
| ETABS: a shell wind pressure coefficient given to an area that had none, and the non-uniform shell load's "Zero Positive Values"; SAFE: a non-uniform shell load | The record of one ETABS file that has a coefficient, two of its fields left empty; the order of the form's three choices; ETABS's own record | One wall with a coefficient of 0.8, and one floor with each of the three choices, saved by ETABS; one slab with the load saved by SAFE |
| ETABS: Convert Current Mesh to User Mesh on a floor the file has, its own mesh option taken away | ETABS's text file after the command (2026-12-31) and its record of a merged floor's user mesh | One floor converted in ETABS and saved |
| SAFE 20.1: a design strip of one segment in a file whose strips all have more; Quick Draw Area Around Point in SAFE | A longer strip of the file with its other segments left out; a slab drawn by its corners | One such strip drawn and saved in SAFE; the command tried in SAFE |
| ETABS: the first restraint of a model with none, a bar size deleted before the end of its list, the smallest font, line, zoom step and shrink factor of Graphics Preferences, and a strip so long that its stations stand further apart than the floor mesh | The record of any other restraint; every later bar one place lower wherever the Engine knows a bar is named by its place; the places the values are read from; 400 stations a strip at most, fewer with many strips | Save each in the Engine, open it in ETABS 23.2, look at the restraint, the column bars and the preferences, and run with slab design |
| SAFE 22.7: an edge release given or taken off | ETABS's E1 and SAFE 20.1's area-edge-release.FDB, the same record | Edge 1 of one slab released for moment in SAFE 22.7, saved |
| A punching opening, rounded corner or null segment in an ETABS 20 file, and a rounded corner or null segment in SAFE | ETABS 23.2's own saves (F6-opening, F6-radius), whose records the older files share | One perimeter with a radius of 55 and a null segment, and one opening, in ETABS 20 and in SAFE, saved |
| SAFE: contours of the shell forces, Strip Forces and soil pressures drawn from SAFE's own tables | The three tables' names in SAFE 23.1's own list (field test of 2026-11-26); their columns taken as ETABS 23.2's | One SAFE model with a design strip and an area spring, run from the Engine, with the three displays opened |
| SAFE: a punching check's specified support size and user effective depth | ETABS 23.2's own saves of the same record (P7: 600 x 500 at 15 degrees; U1: depth 180); SAFE's file has the same perimeter record beside the check | One joint with a size of 600 x 500 at 15 degrees and one with a depth of 180 |
| A user stress-strain curve on a rebar or a tendon in SAFE (ETABS proven, 2026-12-31) | The points ETABS saved for a concrete's, a steel's and an Other's user curve, which stand in the material's own curve and not in the part for its type | One rebar and one tendon with a curve of five points |
| SAFE: a slab in use made stiff, mat, footing, ribbed, waffle or a membrane, and a deck given another type or other values (SAFE 20.1 and 22.7) | ETABS 23.2's own changes of each (GP5b), in the same fields of SAFE's record | One slab made a mat and one ribbed, and a deck's slab depth changed, in SAFE, saved |
| SAFE 22.7 and 20.1: layers put on a slab or wall in use | ETABS's own layered slab and wall (L10 to L12). SAFE 22.7 has the same record; SAFE 20.1's older one has the same 50 bytes, all 0 in every file seen, where the count and the layers go, and the layer is written in ETABS 23.2's format: if SAFE 20.1's layer is another, it may not open the file, so each such save keeps `<name> (no layers).FDB` beside it, with one thickness in their place | A wall changed to layers in each, saved |
| Include Automatic Rigid Zone Area turned on in SAFE (ETABS: a rectangle and a circle are proven, 2026-12-31): a concrete circle, a rectangle, a wall (SAFE 20.1 and 22.7) | A wall's tick is ETABS's own (GP8, C RZY), and a real SAFE 22.7 file has 23 walls with it on. A frame section's has the same place in the form's table and the record's part of the same name, just before the drop panel; all of the 524 seen have it off | The tick set on one rectangle, saved |
| A material made another type while sections use it: they go on a copy of the material as it was (SAFE; proven in ETABS 2026-12-31: ETABS opened concrete made steel and steel made concrete with every value and section kept) | A copied material and a section given another material, each written already | The same steps by hand, saved |
| SAFE: a material's curve made User Defined with no points given | The curve the program worked out for it, which its file holds beside the user's own | Convert to User Defined on one concrete, saved |
| SAFE: beams, columns, braces, floors and walls with a joint between two story levels: drawn, moved, copied and reshaped (2027-01-01) | ETABS 23.2's own saves (refused-5): the joint keeps its depth under its story, in the same fields of SAFE's joint | One beam drawn 1 m under a story in SAFE, moved and replicated, saved after each |
| SAFE: openings of three, five or more corners, drawn clockwise, in a wall or on a floor's corner, a floor or wall made an opening, and walls and ramps of three or five corners (2027-01-01) | SAFE 20.1's own four-corner opening and ETABS 23.2's own saves of the other shapes | One opening of five corners and one wall made an opening, saved |
| SAFE: lines, floors and walls with no section: drawn, and a section taken off or given (2027-01-01) | ETABS 23.2's own saves (R26, W13, refused-4 and refused-5); the area stands in the bay list of SAFE's openings without the opening's mark | One beam, one floor and one wall with section None, saved |
| An opening made a floor or wall again (ETABS and SAFE, 2027-01-02) | It is then an area with no section, which ETABS's own file differs from by the opening's mark only (refused-5); the spring and insertion point it had before do not come back | Assign > Shell > Opening taken off one, saved |
| Walking vibrations of other than 2 Ritz modes a step, a performance check with no demand set, and a steel section given a concrete material or the other way (ETABS, 2027-01-02) | The values stand in the same places as the ones ETABS saved | One of each saved in ETABS |
| SAFE: a tendon with no jacking and no prestress patterns, and a frame's own nonprismatic parameters (2027-01-02) | No pattern is 0 in both places; ETABS's own N3 for the parameters, the same frame record | One of each saved in SAFE |
| A design code picked that ETABS did not pick in a save we have: none left of the codes ETABS 23.2 lists (SJI 100-2020 for joists: ETABS opened the Engine's file with it and wrote it in its own text, J20 of 2026-12-31). The Chinese codes, SP 16.13330.2011 for steel, CSA S16-09 for composite beams and Eurocode 2-2023 for concrete frames and slabs are no longer offered: ETABS 23.2 has tables for them, but not in its Design Code lists, and goes to its own default without a word when a file, a table or its API names one (seen again on 2026-12-31) | ETABS's own picks: only the code's name changes, every code's values are in the file already | Each picked once in its form, saved |
| ETABS design preferences said to be "not proven" in `Seeds/design-preferences-etabs.txt` (the seventh column): picks and numbers ETABS's tables did not take in PR00 to PR28, most of them of the codes ETABS does not list; and the pattern live load factor and utilisation limit of the Concrete Shell preferences, which ETABS sets back to 0.75 and 1 as it opens a file | The place of the item beside them in ETABS's record, and its order in the form. Composite Phi-C and Phi-T, SP 16's reliability factor and the Turkish codes' tendon stresses were settled on 2026-12-31. The ductility type of ACI 530-11 masonry walls and the shell design's rebar material are proven by its forms (E7, 2026-12-31). The four vibration items of BS 5950-1990 and the long term live load ratio of IS 11384 composite beams are proven too: ETABS imported them from its own text and the Engine writes the file it saved (E7, 2026-12-31). The other preferences are proven: the 34 saves read as ETABS's own text and tables say, and every one of them is changed, read back and put back | Each at a value of its own, set in the form, saved |
| ETABS design preferences written since 2026-12-24 at a place no save shows, all of the Chinese codes, which ETABS 23.2 does not pick on the PC we have: the steel code's Ignore b/t, Beam Flexo-Compression, PhiB and grade; the slab stresses at the extreme fibers (plastic strain of SP 16, SC of CSA S16-24 and A23.3-24, the framing type of A23.3-24 and GammaS of TCVN are proven, 2026-12-31) | SAP2000's own steel record has the same items in the same order with the same starting values (DS00 to DSC2); CSA's SC and framing type stand where the other codes' category and type are, with ETABS's own starting value (4, SC3, and 1, Ductile); GammaS and the slab stresses are the words ETABS's text has for those places | One save of each changed in its form |
| ETABS design preferences its .EDB has no place for: Phi Steel and Phi Concrete of CSA A23.3-19 slabs (ETABS's own save loses them; its text file has them, PR09). The Chinese slab code's two smallest rebar ratios are no gap: ETABS 23.2 does not list that code for slabs and the Engine does not offer it (2026-12-31) | The two Phi go to ETABS with the text file. They are put into ETABS through its own tables at the Engine's Run and read back: ETABS took both and kept them through analysis and design (2026-12-31). They are in the .EDB as lines of File > Comments and Log that start with "CSI ProMax design value": ETABS keeps those lines but designs without them, the Engine reads them back when it opens the file. The save's note names them. ETABS drops them each time it saves, so no file can hold them for it; a model opened in ETABS itself, not by an Engine Run, takes them with the assistant's `put_back_design_settings` (2026-12-30) | Nothing: proven at a Run (2026-12-31) |
| ETABS design overwrites of a frame that has no design record of its own yet in SAFE. In ETABS concrete, steel and composite beams, a composite column and a slab's rebar material for design are proven (2026-12-31) | The record is ETABS's own of a frame with none (OW00 to OW19), with the values given; the material by its number as elsewhere | One beam, one column and one slab with none, given one overwrite in ETABS |
| The first design overwrites of a pier or spandrel the Engine has just given to walls, columns or beams, before ETABS has worked it out | Its section worked out from them. Ours equal ETABS's own where a save has one: over 4,000 piers of one wall or several, a pier of a wall and a column (edits3/205), a column alone (127), spandrels of one beam (FS18, design-full) and of one wall (GP10b). A pier with a wall 0.06 mm out of plumb (J05) has each value at its bottom and at its top, and so has a wall that leans 300 mm along its own plane (LEAN1, 2027-01-01, equal in every value). ETABS gives no pier to a wall that leans 300 mm or more out of its plane, and the Engine says so and gives none; between that and upright no save shows it. Whatever stands there, ETABS works the section out again at the Run: a pier and a spandrel with a centre that was not ETABS's, and the section of the wall's former pier still listed, were ETABS's own in every value after it, the overwrite kept (GA, W-leans-pier, 2027-01-01). Several beams in one spandrel and several columns in one pier are ETABS's too (2026-12-31). A sloped top or bottom and three corners are ETABS's own in every value (7 walls, W2 of 2026-12-31): an edge that is not level counts as nothing at that end. Corner thicknesses don't count: ETABS takes the property's own (0.2, not 0.4 and 0.3), and the section of a former pier no wall has any more goes (GA, W-corners, 2027-01-01) | A pier given to a wall and an overwrite set in the Engine, opened and saved in ETABS |
| ETABS pier overwrites: the ductility grade under the Chinese code, which ETABS 23.2 does not pick (2026-12-31). The sizes, sections, material and every section type are proven (OV00 to OV02; EX4 to EX6, 2026-12-31). Design/Check at Check is written as ETABS's text says it, CHECK, and its own table shows Program Determined for it (2026-12-31) | A choice is its place in the list with the sign turned, as Uniform is in Model-C | One picked, saved |
| ETABS overwrites written since 2026-12-24 at a place no save shows: only items of the Chinese codes, which ETABS 23.2 lists in no form and the Engine does not offer, and a composite beam's walking speed, which none of ETABS's forms seen has a row for (AISC 360-16 and 360-22, IS 11384). All others were settled on 2026-12-31 by ETABS's own saves (E6 and E7), each read as ETABS shows it and written with nothing different | The Chinese ones: SAP2000's steel and concrete records have the same items in the same order with the same starting values (DS00 to DSC2); a composite column's record has the same run of factors with values (OW46) | Nothing: ETABS does not offer them |
| ETABS's own table names the connection type of an intermediate moment frame wrongly | ETABS writes BUEEP-4E in its table for every IMF; its text file of the same save has the type picked, by the SMF's list, and the Engine reads and writes that (2026-12-31) | Nothing asked: named here so that the two are not compared |
| Concrete Shell overwrites in the exported text (.e2k) | In the .EDB all of them are ETABS Ultimate 23.2's own, and what the Engine writes is the same: the design section, one layer and two, the covers and shear design (2026-12-31). ETABS's own text names the frame that has the area's number (C1 for floor F1); ours names the area. ETABS's table of these overwrites takes a row without a word and keeps nothing, so only the .EDB carries them | An exported text with a cover imported and saved |
| A Chinese pier's end column depth and thickness and its middle zone reinforcing ratio | They have no place in the .EDB that a save shows (the one they were given until 2026-12-31 is a composite wall's), so they are kept in the file's Comments and Log. ETABS 23.2 does not list the Chinese codes | One Chinese pier with the three set in the form, saved |
| Design overwrites in the exported ETABS text (.e2k): the words of 99 of ETABS's own saves are used (3,347 checked, the same). A word seen under one edition is also used for its sister editions with the same item. What the export names as left out, ETABS leaves out of its own text too: 46 items set to numbers of their own in those saves (BRB factors, Pnc, Eurocode 4's columns, IS 800's K1 and Cb, BS 8110's moment factors, the bottom tee ...) are in none of its text files (2027-01-01) | The export names every one; the .EDB has them all | An ETABS import of an exported .e2k with overwrites, and its table compared |
| The units of a SAP2000 steel frame's Za and Zs (ETABS's are plain numbers, and a composite beam's stud capacity is a force in the file's units: both seen in ETABS, 2027-01-01) | Taken as lengths in the file's units. A composite beam's driving force is pounds in every file (ETABS's own is 65 in files of three unit sets) and is never converted | A SAP2000 file in kN, m with the two set, and SAP2000's own form in other units |
| ETABS composite column TrColType and ColLoc under the Chinese code, which ETABS 23.2 does not pick (Italian GammaOV is proven, 2026-12-31) | The place ETABS gave them, though its table showed the pick before the one asked for | One of each picked in the form, saved |
| A material the model has made another type, given another colour, viscous damping, nonlinear data, acceptance strains, its own stress-strain curve or time dependent values (SAFE; proven in ETABS 2026-12-31) | The fields a new material of that type is given and the reader takes them from | One material changed in each tab of its form, saved |
| A frame section the model has made another shape, given other modifiers, another material, notional size or steel sizes; an auto select list given other sizes (SAFE; proven in ETABS 2026-12-31, a notional size of the user's too) | A new section of that shape and size put in the old one's place with its name; the list a new auto select section is given | One section of each changed in its form, saved |
| A steel channel or tube as a frame section in SAFE (ETABS proven, 2026-12-31); its shear centre and warping constant most of all | The shape number and values ETABS gives both drawn alone in Section Designer (SDALL), in the fields of a steel I and an angle | One of each made in Define > Frame Sections, saved |
| A rebar size given another area or diameter, a tendon section another strand area or material, in SAFE (ETABS proven, 2026-12-31) | The numbers a new one is given | One of each changed, saved |
| SAFE: Set Analysis Options (mesh, SAPFire, design and response recovery, cracking's source and spacings) and the two inclination tolerances | ETABS 23.2's saves of each option (edits3, tables-b); SAFE's file holds the same records with the same values | Each form with one value changed, saved in SAFE |
| SAFE: the slab design preferences' bar size, inner layer, slab type, user stress limits, strength ratio at transfer and live load fraction | The record's order beside the covers and tendon distances, and its values in every SAFE file (#6, 2, 2, 0, 0.8, 0.5: the form's own) | The six changed one at a time in SAFE, saved |
| A floor's mesh option Rigid Diaphragm and Mass Only in SAFE (ETABS proven, 2026-12-31) | Field 40 of the area is 0, -2, -3 and -4 for the form's other four options in its order; -1 is the number between. AS1 did not take it through ETABS's tables | Assign > Shell > Floor Auto Mesh Options, that option, saved |
| A wall's or sloped area's local axes turned (SAFE; proven in ETABS 2026-12-31) | The angle's field, and the three axes in the record turned about axis 3, as a slab turned in plan has them | A wall's Local Axes at 30, saved |
| SAFE 20.1: an area's auto edge constraint turned off; thickness overwrites by corner (2026-12-24) | The field that is 1 in every area of RC-PN and 0 in ETABS's save (A11); the four numbers, all 0 in every area, at the place ETABS keeps them, with no kind before them | Each given to a slab in SAFE 20.1, saved |
| SAFE: a column whose top is moved in plan with its support, loads and groups | SAFE 20.1's own save of a column's top moved (safe20-edits4/12): it is a brace under the next brace label | Edit > Reshape of a column's top in a model with groups, saved |
| A frame's floor meshing option in SAFE (ETABS's is proven, 2026-12-31; SAFE 20.1 and 22.7: all of it, 2026-12-24) | ETABS 23.2's 22 steel examples: the byte that is 1 on exactly the frames whose own .e2k says FLOORMESH "Yes", 0 on every other frame of every save. The byte after it is 1 on all of them, and SAFE's table says Include in Mesh of RC-PN's frames, which have 0 and 1, so it is the choice itself. The .e2k word for a frame left out, FLOORMESH "No", is in no file either | Assign > Frame > Frame Floor Meshing Option on one beam: left out, saved; then Program Determined, saved |

Still not written into the program's own file: bars along the sides of a tee, an L, a box,
a cross and a sector, which ETABS itself drops as it reads its own .e2k (SDBAR): the Engine says so, and to draw them as bar shapes, which it keeps. A turned polygon, a turned line of bars and the Caltrans shapes are no gap (2026-12-31): ETABS 23.2's own Polygon form has no turn and its file and tables hold the corners alone, its LineBar form's Rotation moves the two ends, which are all it keeps, and its Draw menu has no Caltrans shape. The Engine is the same, and writes corners and ends on any slope; ETABS's own save of such a section is still to come (ER, step R4).

Proven since (2026-12-31, NPZ12, ETABS 23.2's own saves step by step, each written by the Engine onto the one before and read the same): soil profiles, isolated column
footings and the point springs made of them (new, changed, a new one in the middle of the list, deleted), slab rib locations (new, changed, taken off), and working planes (new, changed, deleted), all in the .EDB. ETABS also opened a file of the Engine's with ribs, profiles and footings and saved it with all of them. New upright walls of three corners or with a sloped top or bottom (refused before): size, centre, axes and corners are those of ETABS's own seven (ER, W0).

Proven since (2026-12-31, ETABS 23.2 on Ahmed's PC, 109 files the Engine wrote, opened and saved by ETABS):
- A story added on top and in between, a composite wall whose two plates differ, frame releases changed and taken off, floor cracking taken off,
  links with no nonlinear direction, constant modal damping and P-Delta or large displacements of direct integration histories, a pattern on a
  time function, a modal case from a nonlinear one, hyperstatic scales, live load reduction by the other codes of the list (ETABS's text calls
  GB 50009-2012 by its 2001 name), user curves of a rebar and a tendon, a steel channel and tube, section cuts on the left, a curved beam moved
  with its story, spandrel and pier labels, line springs and patterns deleted: ETABS kept each as written.
- The .e2k exported from ETABS's own AS1a.EDB beside ETABS's own text of it: every frame, floor and edge release line the same. ETABS
  imported it, D0396, GP9a and GP9c with no error, and what it saved is what it makes of its own text, but for a floor's joint offsets and a wall's
  thickness overwrites (named), dimension lines, and steel deflection limits in length, which ETABS works out from the ratios. Words no text of ETABS's has shown are left out of it and named.
- User hinge properties in that .e2k: every line of ETABS's own text of its hinges (GP9a to GP9f, and H1 to H3 of 2026-12-31 with Kinematic, Takeda,
  Concrete and unsymmetric BRB hysteresis and P-M3) is the same. Named instead, as no text shows their words: degrading values that differ in
  compression, a proportion of the negative side only, and which frames have a user hinge.

- 131 files ETABS 23.2 saved one after another, each after one more edit of its own (2026-12-31: scripts NPZ, NPZ2, NPZ4, NPZ5 and NPZ6, and 16 forms
  by hand): the Engine reads each, saves what it read onto the file before it, and both read the same, word for word of the text. New with
  them: columns and walls over several stories, a story inserted or deleted past them, two drawn pier sections, five steel I sizes with a
  fillet (area and inertias the same, shear areas within 1.7%), an L column of 4 x 5 bars and a tapered tee, a circle's rigid zone, named
  releases with springs, general pier sections, group All, localized meshing, joint offsets in local axes, table named sets, KBC 2016 (Ss 0.2, SC,
  rock under 20 m), SNiP soil IB, and the Italian, CSA-24, SP 16 and TCVN design items. The text of each is ETABS's own too,
  the Italian steel item kw with it, which ETABS's own table has no column for.
- The last of them (NPZ6 and F13 to F16) add: a diaphragm deleted with joints and user loads on it, a user load at a point, strips on neither layer, a
  steel I turned 15 and 45 degrees, a polygon with bars along one side, a frame the open structure wind leaves out, named releases changed and
  deleted, a composite column's first overwrite and its Eurocode 4 curves, several beams or columns under one label, a story deleted with its
  structure kept, strips from a drawing, and the steel connection preferences.
- Files the Engine wrote, opened by ETABS 23.2 and read back by its own tables with every value kept (R10 to R19, 2026-12-31): a load case whose
  watched joint was deleted, also run; the only pier label, spandrel label and diaphragm deleted, also saved; Tan(Theta) of Eurocode 2-2004, NTC
  2008 and TCVN 5574, the bar sizes of SP 63; a joint made special; and Phi Steel and Phi Concrete of CSA A23.3-19 slabs put in at the Engine's Run.
- What ETABS 23.2 itself has no way to take, so nothing is left to prove (2026-12-31): the long term ratio of IS 11384 and the composite
  preferences of BS 5950, by its tables or its API; and a link property on a frame, for which it has no table. For masonry under ACI 530 its text
  file always says ductility Special and phi 0.8 for shear, whatever the form has: the .EDB holds the form's own, and the Engine reads that.
- 212 more files (D0001 to D0396, each with the edits of those before it): ETABS opened the last one and eight others and kept every edit.
- The composite shear wall, the brace with restrained buckling, the standard joist (also by its envelope), the tee, double angle, double channel, rod
  and custom joist the Engine makes in the .EDB, opened by ETABS 23.2 with every size kept, and drawn again by it with the same values (NPZ15 and
  NPZ16, 2026-12-31). A brace's own inelastic data and an Envelope joist are, in the record and in the .e2k, as ETABS saved them itself. ETABS keeps
  no capacities for a Standard joist, and no Fy or Du for a brace whose curve is EPP.
- The words EV and DV of an Italian NTC function, and slab rebar on layer A or B, by number or by spacing: opened by ETABS as written (NPZ15).
- The Factors tab of the 19 slab design codes: every item, word and starting value as pictured in ETABS 23.2 (CLICKS2 line 10, 2026-12-31).
- ETABS Ultimate's own saves (U1 to U11, V2): slab rebar on layers A and B, a strip's covers given and put back, a strip's end moved, a story added
  above strips, a slab's finite element covers, factor and Ignore PT, a tendon section's area and notes, and a tendon's own jacking and losses in N
  and mm are where the Engine writes them.
- A support line on Layer B (V1-support-B, saved by ETABS Ultimate): its layer is the record's own number, 1 for A and 2 for B. ETABS gave it the
  same name as the one on Layer A; the Engine reads both, calls the second "1 (2)", and saves the file. The exported .e2k now has slab panels in
  ETABS's own words (the test compares them with its text); ETABS has not been given one of ours to import. It drops support lines of its own text.

Proven since (2026-12-23, ETABS 23.2 on Ahmed's PC):
- Every assignment and object load of ETABS's own three saves of them (AS1a given, AS1b changed, AS1c taken off, on 26 frames, 27 areas and 69
  joints of 00-base): the Engine writes each save from the one before it, equal field by field (EdbAssignKindTests). All 63 sets of joint
  supports, frame and wall meshes, end and joint offsets, insertion points, column splices, rebar ratios for creep, tension and compression
  limits, material overwrites, floor cracking, thickness overwrites, edge releases with their stiffnesses, a wall and a floor made openings,
  loads in every direction and a second load beside a first.
- Links from the link form with two or three nonlinear directions: damper, Wen, multilinear elastic and plastic (Kinematic and Takeda), and a
  friction isolator with U3 and U1's damping (GP4). Multilinear plastic links of
  every hysteresis type with its values too (NPE10, 2026-12-31: ETABS's own save and .e2k of each), and an isotropic one, number 0 (ISO2, 2027-01-01; ETABS's own .e2k import reads the word Isotropic as Kinematic, ISO1).
- A link property, a point, line or area spring and a load pattern's type changed after they were saved, a damper and a Wen link with nothing
  nonlinear, and the pattern types Pattern Live, Pattern Live - Auto, Seismic (Drift) and Construction (LC0, LC1, LC2).
- A slab, deck, wall or diaphragm in use changed to another type (GP5a, GP5b): stiff, mat, footing, ribbed, waffle and membrane slabs, a
  ribbed slab made plain, the three deck types, a wall made membrane, a diaphragm made rigid or semi-rigid. Every field is ETABS's own.
- Define > Frame Sections opens on a file with the Engine's new steel I, angle and pipe (NP05-FIX). ETABS closed there on NP01, whose steel I and
  angle counted an outline they did not hold (Engine 0.4.113 to 0.4.119); such a file is put right at its next save.
- A definition in use given another name: a material, a frame section, a slab (a wall section is in the same list), a load pattern, a load
  case, a combination, a group, a diaphragm and a line spring. ETABS changes the name in its own record and nothing else (RN1, RN5). It
  leaves the load case of a renamed pattern with its old name.
- A concrete's, a steel's and a rebar's strength changed, and a group, a diaphragm and a material deleted before others (RN2, RN3).
- A point spring and an area spring in use given another name (RN8), each deleted before one in use, and a material deleted before a slab's
  (RN9). Until RN9 an area spring deleted in the Engine was refused.
- A steel's and a concrete's weight, U and A changed (RN10). ETABS's API leaves G and the other directions' values as they were; the
  Engine gives all of them, as ETABS does for a new material.
- A concrete rectangle in use given another size (RN6). Its material changed is still said not proven.
- Design strips: one past a wall's corner, which makes no station; one that starts on a floor's edge beam; four different widths; and one
  with a bend (STW1, STW2, STW3, STB1). A story deleted above a strip (STS2).
- Slab rebar put in through ETABS's tables (RB1). Until then the Engine wrote it on the wrong story of a model of two stories or more, with the
  depth's sign turned round.
- Angles with two thicknesses: 308 of 308 sizes are ETABS's own.
- Torsion constants at the Run: one plain section's row sent back as it is makes ETABS work every section's values out again (NPZ11 step C4, 2026-12-31:
  all nine sections checked, three castellated, three cellular and three precast; a castellated one's torsion went from 648547 to ETABS's 646997).
- 1,152 more metre sizes (1,080 steel I, 72 trapezoids): ETABS's own values are in the list (SWEEP18). Six trapezoids 600 wide at the
  top and 200 at the bottom are not: their plastic axis was not read.
- 1,991 more steel I sizes and 246 of 252 trapezoids in mm: the rules give ETABS's own values. The other six trapezoids' are in the list.
- 159 trapezoids almost a rectangle or very wide, 84 fillet radii and 12 small angles: ETABS's own values are in the list.
- A second frame on a column, a brace or a reversed beam: ETABS opens the file (NP01). It drops a second frame on one line when it
  opens and saves the file again, also in FP1, a file it wrote itself, so the save says that.
- The connection's Design Code and the plate schedule's Horizontal depth: ETABS read ours and kept them.
- The other connection preferences: ETABS opened 19 changed values and saved them unchanged (NP03). They stay in the list above until its
  form is seen to show each in its own box.
- The connection's Bolt Types, Hole Types, Number of Bolt Column, Anchor Rod Material, Anchor Rod Heads and Nuts, the plate schedule's Default
  Mode and a combination picked for the connection design: ours equal ETABS's own saves (W30, one change at a time).
- Bars of a shape's own, each side and corner unlike, on a rectangle, a straight wall, a pipe and a polygon, by spacing, and a rectangle's by
  number: ours equal ETABS's record and it counts as many (SDBAR). On a wall ETABS drops the corner bars, and a pipe has one number for both rings.
- A 3D model's .dxf turned to its up direction (Y in F20 and F20M, X in F20X; -X, -Y and -Z go by the same rule), floors from 3D faces and an older
  polyline, a wall, and Ignore Lines Shorter Than, which stays in mm in a model shown in kN, m: as ETABS's own import, a brace at insertion point 8 and a
  wall's foot pinned (2026-12-31).
- A story deleted with Keep Existing Structure at Story, with all that names it: F02, F03, F13 (strips, wind, diaphragm) and F21 (seismic loads that end on
  it, which end on the story above, or start on it, which start at the story below; a wall overwrite). A gauge and a walking vibration go with their floor:
  ETABS leaves their story number as it was, so they stand on another floor or on the base.
- A 3D model's .dxf lines on a column and a beam that are there, and a new brace: as ETABS's own import (W32): no second frame, the beam at insertion
  point 8, the base joint pinned.
- An L: the torsion constants of all seven sizes are ETABS's. On one, 600 x 500 x 150 x 200, ETABS leaves the left column of its mesh out,
  which makes it a fifth less.
- The shear areas of a drawn section: ETABS's rule is found (SdShapes.ShearArea) and gives its own values to the last digits on every shape of
  SDALL and SDBAR, upright, turned by any angle and several together, and on E9's mixed section; a steel pipe's are within 0.006%.
- A concrete shape turned by any angle: ETABS's record and values; the torsion constant is its own too, within 0.005% at worst (2027-01-01).
- One concrete rectangle to be designed, or wider than deep: ETABS's own two (NP-SD-DESIGN, NP-SD-WIDE) have our values.
- Section Designer: every other shape (concrete rectangle, circle, tee, box, pipe, cross, straight wall, sector and polygon; steel I, channel,
  tee, angle, tube, pipe, plate, rod and arc; one bar, a line, rectangle, circle and arc of bars; reference points, lines and circles),
  several together, a rectangle and a circle with bars of their own, and the composite column and Other design types. SDALL holds ETABS's own
  record of each, which ours equals, and ETABS opened nine of our sections and saved them unchanged (NP04). Area, inertias and
  plastic moduli are ETABS's; the torsion constant is ETABS's own to the last digits, a sector's within 0.03% and a pipe's within 0.007% (2027-01-01).

Strain gauges are in the .EDB and the .e2k as ETABS 23.2 Plus saved them (GA1 and GA3 on Ahmed's PC, 2026-12-23): every direction
and kind, record for record. A line gauge with no property is ETABS's own record too (F13-0, 2026-12-31), and ETABS opened and kept a line and a quad gauge without one
(R19, 2026-12-31). Only the layout of the two forms is not proven.

Slab panels and support lines in ETABS's .EDB are ETABS's own records since 2026-12-30 (ULT2 and ULT3, saved by ETABS Ultimate 23.2 on Ahmed's PC:
"Slab Panel", format 3, and "Support Line", format 4). What the Engine writes for the same two is the same, item for item, and ETABS's files with them
are written back byte for byte. No copy without them and no `.EDB.panels.json` is kept beside an .EDB for them any more, and an Engine run has them.
An .EDB saved before with the old guess is put right at its next save. Not tried yet: an .EDB with one the Engine drew, opened in ETABS.

In SAFE's .FDB they are still a GUESS (Ahmed 2026-12-23 and 2026-12-24: "i don't want anything to wait"):
- a slab panel is SAFE 16's own record (S_PanelObject, format 2: 18 of them in three SAFE 16.02 files);
- a support line is made up after the slab panel's, name and all (SupportLine, format 1).

**SAFE may refuse to open a file with either**, because it finds what to read by the record's name. So:
- every save with one names them as not proven and keeps the same file without them beside it, `<name> (no slab panels).FDB`: open that one if SAFE refuses the other;
- an Engine run's copy never has them;
- they stay in `<name>.FDB.panels.json` beside the file (Core `PanelsKept`), which must stay with it when it is moved.

The one save that settles it: a model with one slab panel and one support line from SAFE 20.1 (asked of Ehab as safe20-panels-1.FDB). SAFE may well
use ETABS's two records above, as it does for slab rebar, but no file of SAFE's shows it.

In the .e2k both are lines just before its end that start with `$ CSI ProMax`. ETABS takes a line starting with $ as a heading or a comment, so it does
not get the object from there; the Engine reads them back. ETABS Ultimate's own words are known now (SLABPANEL and SUPPORTLINE, each on joints; ULT4)
and are not written yet. ETABS 23.2 opens our .e2k with these lines in it, and leaves the lines out of its own (GA5, 2026-12-23).

A slab panel is also offered to an open ETABS through its table Slab Panel Geometry when a file the Engine wrote is opened there with CSI ProMax.
ETABS 23.2 Plus does not take it: the table has no fields to fill there, and setting and applying it both failed (GA4, 2026-12-23); the save names the
panel then. Support lines have no table.

Proportional damping by a period or frequency ratio of a mode is as SAP2000 saved it in both direct histories (CD1, 2026-12-23), in both modal
histories, in response spectra (S1, 2027-01-01) and as a direct history's additional modal damping, whose constant, proportional and interpolated kinds and overrides by mode are the
same too (NPQ10 M1 to M4, 2026-12-31).

Consider Collapse is as SAP2000 saved it for everything it can remove: groups, joints, frames and areas (CD2, CD3), cables, tendons,
solids and links (CK3-collapse, 2026-12-31), byte for byte.

Forms built without a picture of the program's own: SAP2000's Consider Collapse; ETABS's At Angle(s) grid lines (length and label).
SAP2000's Integration Parameters, Soil-Structure Interaction and Soil Profiles of a time history in the frequency domain too (the values are as
SAP2000 saved them, FD1, 2026-12-23).

A material made temperature dependent, or given other temperatures, is written as SAP2000's saves of one are (DB-TD-ST, -CO, -RB,
-TN, 2026-12-23). A material made plain again keeps the one set of values it is given, as SAP2000's own does
(steel, concrete, rebar and tendon, NPQ10 T1, 2026-12-31).

## SAP2000 20 to 26.2's own files (.SDB), saved in the version they have (2027-01-02)

Proven in SAP2000 26.3 (2027-01-02): a whole building with hinges, a solid, links, areas and a constraint opens in every version held (17, from 20.1 to 26.2), and all 172
drawings and edits of the sweep open in 20.1, whose text export equals what was drawn. In the other versions the 172 were only read back here (21.1, 22.1, 23.3, 24.3, 25.1, 26.0).
No SAP2000 older than 26.3 has opened one. Not seen yet:

- Which of the last three numbers of an older hinge property is the frame's place, as the one 20.1 file's hinges are all on frame 1.
- A concrete beam's automatic hinge drawn in an older file with "save fibre response" No is read as Yes by SAP2000: the older hinge has no place for it that we know.
- A steel, concrete, aluminum or cold formed frame new in an older file has the start of 26.3's design overwrites. Equal byte for byte for steel in 25.2; for
  concrete before 24 the two whole numbers at byte 112 are left out.
- An extruded solid has no edge constraint in a version whose solids have no place for one.
- SAP2000 20.0, 20.2, 21.0.2, 22.0, 23.0.2 and 23.0.4: no file of them was there; written by the nearest version's rules.
- A new Dead pattern's limit state choice, and the 0 of a field whose meaning isn't known.

## SAFE 20.1's own file (.FDB)

SAFE was only ever seen saving the changes in Ehab's files (branch `ehab/safe20-own-saves`). These are written from the
nearest record: ETABS's save of the same thing where it keeps the same record, SAFE's own table or .f2k otherwise. They are
built one after another in one file by `Safe20UnprovenTests` (set `CPM_SAFE_UNPROVEN_OUT` to keep it), for someone with SAFE
20.1 to open once.

| What | Built from | What a save would show |
| --- | --- | --- |
| Every change saved into SAFE 20.0, 20.3, 21.1, 21.2 and 22.0 to 22.6 (2027-01-02; 20.3 since 2026-12-30) | SAFE 20.1's own steps for 20.0 to 21.2 and 22.7's for 22, on the file's own records; a record in a format the file does not keep stops the save. 20.0 is read from four of CSI's own examples and 20.3 from a real model; there is no file of 21 or of 22.0 to 22.6 here, so they are read by the versions beside them, and only when the whole file fits byte for byte. 144 drawings and edits, each saved into a file of 20.0 and of 20.3 and read back; 21 tried on a 20.3 file under 21.1's number. No SAFE has opened one | One of each version's own files, a beam and a slab added in the Engine, saved and opened in that SAFE |
| The first beam or column of a SAFE 22 or 23 file that has none (2027-01-02) | ETABS 23.2's own new model, whose frame record SAFE 23.1 keeps too | A SAFE 23.1 file with a slab only, a beam drawn in the Engine, opened in SAFE 23.1 |
| The first column of a file that has none (SAFE 20.1, 20.3 and 22.7; refused until 2026-12-31) | One of the file's beams made a column by what differs between SAFE's own beams and columns (20.1 and 22.7), or with no beam a column of SAFE 20.1's own example; its joints from the file's own. SAFE's columns taken out of its example and one put back is SAFE's record but for what a run fills in. No SAFE has opened one | A SAFE file with a slab and no column (`column-0.FDB`), then the same with one column drawn below the slab (`column-1.FDB`). A SAFE 20.3 or 22.7 file with no beam either is still refused |
| The first support of a file that has none, as a wall drawn from the base gives (SAFE and ETABS; refused until 2026-12-31) | One of the file's own free joints with the support record, which is the same in every save held (SAFE 20.1, 22.7, 23.1, ETABS 23.2). No program has opened one | A file with a slab and no support (`wall-0.FDB`), then the same with one wall drawn from the base up to the slab (`wall-1.FDB`) |
| A column drawn between two points, a column on the plan point of one over several stories, a sloping wall deleted | ETABS's saves (R41, M03, S02) | The same drawn in SAFE |
| Column sections: bar sizes | ETABS's column bar record. The bars drawn in the section follow its cover, ties, bar size and counts (bars that do not fit are left as drawn), as on every column of Ehab's saves and of the ETABS and SAFE 22.7 files | A column section with other longitudinal and tie bars |
| A second temperature load on a floor that has one | ETABS keeps a frame's second temperature as a record after the first (E2, 2026-12-14) | A floor given two temperatures |
| A wall property's thickness or modelling type changed | The thicknesses a new wall property gets (`CPM-W8` from Wall1) and a slab's modelling type | One wall property made thicker |
| Punching: Edge 2, Edge 4, Corner 2 and Corner 4 | The places counted on from Edge 1 and 3, Corner 1 and 3 | One of each |
| Slab design preferences for post-tensioning (PTCGSTop, PTCGSBotExt, PTCGSBotInt); the cracking option MinCompRat | The same record's fields in the order of SAFE's table | One of them changed |
| The two joints SAFE made for a strip, once the strip is deleted: they go with it | SAFE's own delete of a beam (its save 16), and `strip-new` the other way round | A strip drawn, saved, deleted and saved |
| Design strips made None, or taken off, with strips crossing them | Ehab's strips | A strip crossing two others, made None |
| Tendons: another slab depth, other spans, no jacking, a model in kN and m | `tendon-new` and `tendon-layer-b` | A tendon in a slab that is not 10 in deep |
| Slab design codes other than ACI 318-19 and 318-14: ACI 318-11 and 318-08, AS 3600-2018 and 3600-09, BS 8110-97, CSA A23.3-14, Eurocode 2-2004, Hong Kong CP 2013, IS 456:2000, NZS 3101:2006, Singapore CP 65:99, and their factors | The slab record of every SAFE 20.1 and 22.7 file holds each code's factors at once, in the order of the programs' tables; ETABS 23.2 changed only the code's name in the same record (edits3 186, 196). The names from Eurocode on are ETABS 23.2's list, SAFE's list being pictured to CSA A23.3-14 only. AS 3600's three factors also go to the frame preferences, as SAFE's OK did | `slab-pref-code-2`: the Design Code list pictured whole, then one save with BS 8110-97, one with AS 3600-09 and one with IS 456 |
| SAFE: the slab design factors of Italian NTC 2008, SP 63.13330.2012 and TS 500-2000, Eurocode 2-2004's GammaSteel, country, combination and class, NTC's combination; the seven allowable P/T stresses, the pattern live load factor, and on SAFE 22.7 ignore Pu, increase flexural rebar and shear lambdas | The slab record holds the codes one after another by name, each with its table's items in order and that code's own defaults (15 in a row for SP 63); the stresses stand before the live load fraction with the form's 3, 3, 0.6, 6, 6, 0.6, 0.45; the last three are at ETABS 23.2's places in the same record | Each one changed in SAFE's form under its code, saved |
| SAFE: the slab design items of AS 3600-2018 and 3600-09 (DuctClass, SlabAsMin), IS 456:2000 (IncreaseFlexRebar, SAFE 22.7), Chinese 2010 (Gamma0, NegMomMod, LLCoeff) and, on SAFE 22.7, CSA A23.3-19 (PhiSteel, PhiConc) | ETABS 23.2's own places in the same record, where every SAFE file holds the item's default; CSA A23.3-19's three factors stand just before CSA A23.3-14's in SAFE 22.7's record only, as the newer AS 3600 stands before the older | Each one changed in SAFE's form under its code, saved |
| SAFE: Chinese 2010's four slab stress limits (InitExtTen, InitExtComp, FinExtTen, SusExtTen), written where the other codes' limits are | ETABS 23.2's saves of the code show InitExtComp and SusExtTen there (PR00 to PR28), and the two others stand between them | One save with the four changed |
| SAFE: Chinese 2010's MinNegRRatio and MinPosRRatio | ETABS's own save loses them, and no SAFE file shows a place. They are kept in the Engine's file beside the .FDB, shown again on opening, and put into SAFE through its own preferences table at the Engine's Run, read back there and named if SAFE does not take one. Looked for again on 2026-12-30: no file at hand shows more | One Run of a Chinese 2010 model in SAFE; one save with the two changed |
| A slab design code newer than the file's SAFE (ACI 318-25, Eurocode 2-2023, KDS 14 20 00:2022; CSA A23.3-19 in 20.1) is refused by name: that SAFE does not have it | The code lists of SAFE 20.1 and 22.7 | Nothing: it needs a newer SAFE |
| A trapezoid of a size SAFE was not seen to make | The closest torsion rule found: ETABS's mesh with about 90 elements, plus the area times the square of the centroid's distance from mid-depth. It is 0.06%, 0.12% and 0.06% off SAFE's own constant on its three saves (ETABS's own rule: 1.3%, 3.9% and 1.0%) | Two more sizes |
| Steel I, trapezoid and circle in a model that is not in inches; a steel I with very thin parts | The rules of Ehab's saves, which hold a section's proportions only: the same numbers typed in kN and m give his values | One of each in a metric SAFE model |
| Slab rebar in a SAFE file of more than one story | Its story is counted from the top, as in ETABS's own save of the same record on two stories (RB1); Ehab's saves are all of one story | One drawn on the lower of two stories. SAFE 20.1's table Slab Rebar Object Geometry has no story field (Ehab, 2026-12-23), so only its window or the record shows it |
| Tendons and slab rebar moved with their story (a height changed, a story added or deleted below) | The elevations their records hold | One tendon and one slab rebar, the story's height changed |
| Slab rebar drawn in a model that is not in inches | Ehab's slab rebar saves, SAFE's 12 in default spacing turned into the file's unit | One drawn in a metric SAFE model |
| A steel I with two different flanges and a fillet | `sec-steel-i-2` and `sec-steel-i-fillet` together | The same made in SAFE |
| A linear link added from its table rows (SAFE's own forms have no links) | ETABS's link record, and SAFE's own Link1 in a file that has no link | One in a SAFE model |
| A grid line moved, or its bubble's side and the line shown or hidden changed | ETABS's grid line record (its series 3 save 166), which SAFE's file has in the same shape; objects on the line stay where they are | One grid line moved, one hidden, in SAFE |
| Display colours, table sets | ETABS's records | One of each |
| A load case already in the file, changed: its loads (added, taken off, factor, pattern), its start, its P-Delta or large displacements, a modal case's number of modes; a linear, modal or staged case that starts from a nonlinear one (SAFE 20.1 and 22.7) | The fields a new case is given: 8 the start, 17 and 18 the loads, 29 the modes, 30 the geometric nonlinearity. ETABS's saves hold the nonlinear case's place in field 8 of a linear case (`SWEEP17m`: Dead, Live, PX on P-DELTA) and of a staged one (`b5-staged-initcase`), with every other value as from zero | Dead made 1.2 Dead + 0.5 Live from a nonlinear case NL1, NL1 made P-Delta, Modal made to start from NL1 |
| SAFE 20.1: a frame's automatic mesh, output stations by spacing, rebar ratio for creep, line loads in global X or Y, tension and compression limits, material overwrite, floor cracking, joint offsets and stiffness transform; an area's mesh option, insertion point, floor cracking, joint offsets, an edge released in other directions or with a stiffness, material overwrite, local axis angle, loads in any direction but down; a joint's supports other than pinned and fixed; a ground displacement taken off, a temperature | ETABS's own fields of the same records (AS1a to AS1c), which SAFE's file has in the same places (its frame 8 places earlier from the curve on); the slab's mesh from RC-PN itself, which is cut at beams, walls and grid lines | One of each changed in SAFE 20.1, saved |
| A hyperstatic case given another base case or support | Field 10, as a new one; Springs and Restraints in field 11, as `case-hyper` and `case-hyper-restraints` | One given another base case |
| A load case made another type: Linear Static, Nonlinear Static, Staged Construction, Modal - Eigen, Modal - Ritz or Hyperstatic (SAFE 20.1 and 22.7) | The record the writer makes for a new case of that type, put in the old one's place under its name and GUID, so combinations and cases that name it still do. | A linear case made nonlinear, then modal | One given another base case |
| A Nonlinear Staged Construction case, new or given other stages (SAFE 20.1 and 22.7): each stage's name, duration, output, comment and operations on a group or story, results saved, step limits, start | ETABS 23.2's own saves (`tables-a-SC-A` to `SC-C`, `b5-staged-initcase`), whose load case record is SAFE's. Remove Structure and Load Objects If Added are 2 and 3 as in SAP2000's saves, whose Add Structure and Load Objects are ETABS's 1 and 4. Refused by name at OK: other objects, results saved two or more times a stage, time dependent materials, other nonlinear parameters | One case of two stages, with each of the four operations |
| A Modal - Ritz case, new or with other loads (SAFE 20.1 and 22.7) | ETABS 23.2's Ritz case on Dead (`178-modal-Ritz-Dead`): type 7, a load each with a target of 99 % and no limit on cycles. An acceleration is load type 2 with 1, 2, 3 for X, Y, Z, as the reader finds it in ETABS's files. Another target or cycles is refused by name at OK | One case on Dead and UX |
| A line spring property renamed, given another stiffness, deleted (SAFE 20.1 and 22.7) | A frame holds its spring's place in the list, not its name, so it follows a rename; a delete moves later places down one, as ETABS's delete of a slab property (D4) | Two line springs on two beams, the first taken off its beam and deleted, the second renamed |
| A design strip whose width at its end, or on its left and right, differs | ETABS's strip record: the four widths, start left and right, end left and right | A strip 1 m wide at its start and 2 m at its end |
| The size of a point load (Load Size X, Y, for punching) | The two lengths after a joint load's moments in real SAFE 22.7 files | One load of 300 x 500, to say which of the two is X |
| The size of a point load in the .f2k (X Dimension, Y Dimension) | ETABS 23.2's table of the same name, Joint Loads Assignments - Force | A .f2k of SAFE's with a point load that has a size |
| New Model with its own story names (Model Datum Name and the two others) | SAFE's start file with a story added and its stories renamed, each written as ETABS 23.2 saved it | A SAFE save with a story renamed |
| A new SAFE model (File > New Model) | SAFE 20.1's own small example, emptied; every object, section and load as the steps above | The .FDB of one template opened in SAFE 20.1 |
| A concrete rectangle resized in place | The same section made new | `ConcCol` made 500 x 600 |
| Concrete Tee sections other than SAFE's own 30 x 30 x 8 x 8 in one: the torsion constant of another size, a web that tapers, Ignore Flange off, a tee as a column, and every tee in SAFE 22.7 | SAFE 20.1's own `TEE1` and `TEE2` (`last-values-1`), which ours equals field for field. The torsion constant is Roark's sum for two rectangles, which gives SAFE 20.1's own tee and L to the last digits (22.7: ETABS's own values, `TEEL`). In 20.1 the web's thickness at its tip goes in both fields 16 and 17, because no save says which one is the tip. A tee or L column's bars are drawn as in ETABS's own | A tee 40 x 30 x 6 with a web of 10 at the flange and 8 at the tip, Ignore Flange off; the same as a Column Section |
| General sections, new or changed (SAFE 20.1 and 22.7) | ETABS's own General sections (Example 01's CP1), the same record; SAFE 20.1's fields one place later. I23, the principal moments and their angle follow from the values typed | A General section with each of its values a number of its own |
| A tee or L with Mirror About Local 2-Axis or 3-Axis in SAFE 22.7 | ETABS 23.2's own mirrored tee and Ls (`TEEL`, TL3 and TL4): SAFE 22.7's section record is the same one, so the ticks go in the same two bytes (0.4.121 to 0.4.125 looked for them in the wrong place, and saved no concrete tee, L or General section into SAFE 22.7's file or ETABS's) | One mirrored tee saved in SAFE 22.7 |
| Concrete L sections other than 30 x 30 x 8 x 8 in with no Mirror tick or the one about axis 2; a mirrored tee of another size; an L about axis 3 or both; all of them in SAFE 22.7 | SAFE 20.1's own `L-none`, `L-m2` and `T-m3` (`safe20-sections-l-tee`), which ours equal in every value compared. The torsion constant is Roark's sum for two rectangles, SAFE's own to the last digits where both thicknesses are the same; the corner's part with two different ones is not known | `L-default`: an L as SAFE's form comes, and one with a web of another thickness than the flange |
| A concrete section's Section Type changed between Column and Beam (SAFE 20.1 and 22.7) | SAFE's own ConcCol and ConcBm, which differ in one number of the rebar record; ETABS's same change on a column (153 of series 3), which keeps the column's bars. A column's bars are drawn as in any other column | ConcCol made a Beam, and ConcBm made a Column |
| Project information, the log, the order of load cases, dimension lines | ETABS's records | One of each |
| A combination of the file given another type (Range Add with them), other factors, cases or combinations, notes, or made a default design one (SAFE 20.1 and 22.7) | A new combination of that type (SAFE 20.1's own saves of four types; ETABS's of Range Add): its type and loads go into the old record, whose place, GUID and design choices stay. Notes is SAFE's own field; the default design mark is ETABS's (K06), five places later in SAFE 20.1's record | One combination changed to Envelope with a factor changed and notes given |
| The order of the load patterns changed | The load cases' order (E6): the records move, and each place that names a pattern by its number follows | Two patterns in another order in Define > Load Patterns |
| A combination, load case or load pattern deleted while a table set shows it (every program's file) | It goes out of the set, and a later one's number comes down one | The same delete, saved |
| A point spring's nonlinear option (Compression Only, Tension Only, Elasto-Plastic) and its four values (SAFE 20.1 and 22.7) | The five fields after its first period, in the order of the program's own table (soil profile, footing, period, option, the values); every file at hand holds 0 there and says None | A point spring made Compression Only |
| A point, line or area spring's colour and notes changed (SAFE 20.1 and 22.7) | The Color and Notes fields of its record | One spring given both |
| A line or area spring's nonlinear option (None, Compression Only, Tension Only, Elasto-Plastic) and notes, the four elasto-plastic values | Real SAFE 22.7 rafts hold 0, 1 and 2 at the option's place, and an ETABS file whose table says None for all holds 0; the four values are the record's last four, 1 in every new spring | An area and a line spring Elasto-Plastic with 2, 3, 4 and 5, and one Tension Only |
| The concrete a new slab, wall or deck starts with: the first in the model's order | SAFE 20.1's new slab and concrete sections start with CONC (pictures of a model whose material list was not pictured) and its Define Materials list is in the file's order. The new wall and the deck data form were not pictured | Add New Property with a second concrete defined after, and one before, 4000Psi |
| A slab's Orthotropic option and effective thicknesses 1, 2 and 12 | The three thicknesses after the waffle ribs (8 in in every property) and the yes/no after them | A slab made orthotropic with 5, 6 and 7 in |
| A nonlinear case's short term floor cracking, and a long term one with the user's own creep and shrinkage | The case's CrackSec record (SAFE 20.1 only), whose long term with the material's creep SAFE has saved | One case of each |
| A beam's cover From Preferences (Beam Design Overwrites) | The order of the form's three choices: From Section is 0 and User Specified 2 in SAFE's saves | One beam with it |
| A strip through three points or more | Two strips of a real SAFE 22.7 raft, each of two segments: the stations and support numbers run on along the strip, every joint on it lists it | One strip with a bend |
| Advanced Modeling Options: 2D Plate | The six active degrees of freedom, as ETABS keeps a plane model | 2D Plate ticked in SAFE |
| A temperature on a beam or column that is not the same at the top and the bottom | Real SAFE 22.7 models, which keep a top and a bottom temperature as a floor's | One beam with 20 at the top and 10 at the bottom |

SAFE 20.1 has read these from our own file as they were made (Ehab, 2026-12-23, #784 comment 7990348981: 30 of the 33 changes of
`safe20-not-proven.FDB`, through SAFE's tables by its API, not looked at in the forms). They are off this list for SAFE 20.1 and
stay not proven for SAFE 22.7, which nobody has opened a file of ours in yet:

- Frames: a brace, added mass, partial fixity, insertion point, end offsets, line spring, the least number of output stations, a
  beam's end moved to another joint, a column above another one; a story added.
- Floors: three corners, a corner moved, reversed, made an opening, a second uniform load of one pattern. A null line with its slab line release.
- Punching: Stud Rails, Radial, Edge 3 and Corner 3. Slab design preferences Phi Tension, Phi Compression and Clear Cover Bottom.
- Strips: another rebar material, a column beside the line, made Column or Middle where not all the strips crossing are marked. A
  tendon on layer Other. A hyperstatic case with scale 1.1. A section cut turned about Z.
- A floor's temperature: SAFE read ours, and showed a fault with it. SAFE keeps a top and a bottom temperature, not one with a
  gradient, and a uniform one was written elsewhere until then. Both are now written where SAFE reads them.

SAFE 20.1 also saved our file again with nothing changed (`safe20-not-proven-saved.FDB`, 2026-12-23), and all 33 changes are in it as we wrote
them. The program put four small things its own way, now written so: a point left behind by a moved beam end is taken out, a new rebar or
tendon material gets its placeholder curve, a beam's design is concrete, and a new column on an added story is marked on that story. It also showed
where Springs and Restraints of a hyperstatic case are. SAFE keeps the bars drawn in a column section and a trapezoid's torsion constant
as they are in the file and does not work them out again, so that save cannot prove those two rows.

Not known: SAFE's exact rule for a trapezoid's torsion constant. About 25,000 meshes and closed formulas were tried on 2026-12-23; none gives all
three saves to the digit.

Proven since, by SAFE 20.1's own `safe20-sections-l-tee.FDB` (Ehab, through its API, 2026-12-23; the test "safe shapes" writes each and gets
SAFE's values): a Concrete L, an L mirrored about axis 2 and a tee mirrored about axis 3. SAFE made them as column sections with the bars of
another section left in them; their Section Type and bars are not compared.

Proven since, by SAFE 20.1's own two saves of its forms (Ehab's `last-values-1` and `last-values-2`, 2026-12-23; the test
"safe20 last values" writes each and gets SAFE's records, field for field). Off this list for SAFE 20.1, not proven in SAFE 22.7's file:

- A column section's drop panel (on, two sizes, slab property) and column capital (on, two sizes, height).
- A concrete tee's design flange: from the analysis, from the slab, or user specified with its width and slab depth.
- A beam's design overwrites: user specified covers at the top and bottom, LLRF, Ignore PT.
- Rigid Diaphragm At Top, Ignore Vertical Offsets.
- A long term crack with creep and shrinkage from the material, its age, aging, tolerance and iterations.

### SAFE: frames divided, reversed and joined (2027-01-01)

Ahmed 2027-01-01: "assume and we will check later". Saved into SAFE 20.1's file and read back the same here; SAFE itself has not opened them.

| What | Built from | What would prove it |
| --- | --- | --- |
| A point or trapezoid load shared between the parts of a divided beam, or put at its place on a joined one; a load of a reversed beam stays at its relative distance | ETABS 23.2's own DIV1, JOI1 and REV1; SAP2000 26.3's own divide and join give the same (N1, N2) | SAFE's own divide, join and reverse of one beam of each |
| A column or a brace divided, its new joint between two story levels | ETABS 23.2's DIV1 and its joints between levels | The same in SAFE |
| A column or a brace reversed (its first joint above its second), and a beam turned about its axis reversed | ETABS 23.2's REV1 | The same in SAFE |

## SAFE 20.3's own file (.FDB)

Written since 2026-12-30 as SAFE 20.1's file is. We have models of SAFE 20.3, but no save of SAFE's with one change in it, so **every** change
to one is said to be not proven. What it rests on:

- All but eight kinds of record have SAFE 20.1's format number. A changed file whose record is in a format SAFE 20.3 does not keep it in is not written.
- Fourteen kinds of change were saved into a real model and read back the same: a load pattern, a combination made and one deleted, slab and wall
  thickness, a material, a floor made, deleted and given another slab, a beam made, deleted and given another section, a floor load, a support.
- A floor ETABS exported has no support, no column and the loads from above in the same case. A new support, beam and pattern are made from what it does have.

What a save would show: each of these made in SAFE 20.3, one a file.

## A Run in another version, by text file

Built 2026-12-30, run in no program yet. The Run's lines name what the text file could not say. SAFE's own text
files show no spectrum case, no Ritz case and no spectrum function, so since 2027-01-01 those are written in tables named and laid out as ETABS 23.2's
(a modal case's shift, cut-off and tolerance too), and the Run's lines and the file's notes say so. They read back the same here; what would prove
it is one .f2k exported by SAFE of a model with a spectrum case and a Ritz case, or ours imported. A newer SAFE opens a copy of the .FDB itself instead, with nothing left out.

## SAP2000 26.3's files and windows

Built from SAP2000's own help on 2026-12-23, then compared the same day with SAP2000's own files of one model (SF1: frames,
shells of four and five corners, a solid, a cable). The .dxf entities, the SASSI House file (byte for byte) and the saved
model settings (.sdbi, the whole model file) are the same, Capture Picture has its four items, and Advanced Report Writer's forms are
built from their pictures, with its .rtf of SF1d the same line for line but for SAP2000's licence line. The Straight pipe added to a model at the
origin has SAP2000's joints, areas and section. What those files do not show:

| What | Built from | What a save would show |
| --- | --- | --- |
| Advanced Report Writer: SAP2000's logo and licence line are not put in. A table's numbers are in full when Show Unformatted was last ticked for the tables shown, as SAP2000 remembers it (C12.rtf), and formatted otherwise (SF1d.rtf). SAP2000's own .fmt is read and written (its default file's 261 tables go back byte for byte), and so are its sort, its Quick, Basic and Advanced filters, the columns' order, splits and width units: SAP2000's four files of 2026-12-31 read as its form shows them, and the first, given the format of each other, is that file but for the text width and decimals of one or two word fields. A report of a pushover's Joint Displacements with a format file filtered by joint and by length (between 50 and 200 mm) is SAP2000's own line for line, its two parts and column widths included; Between leaves its two values out (2027-01-02). SAP2000's form has no decimals for a movement. Not seen: a filter's value in a unit other than a length's (N and mm are assumed), and the two values of Not Between; named reports are the Engine's own files | C12's report of sections, texts, a picture, a cover page and a contents list, in all three kinds (2026-12-31): the same but for what is named here | One table filtered by a force in SAP2000 |

## SAP2000 26.3's own file (.SDB): loads, cases and objects

Written on 2026-12-23 beside SAP2000's own saves C1a to C2i (each read as SAP2000 exports it and written the same). What those saves
do not show is written from the nearest of them, and the save names it:

Solved with SAP2000 26.3's own saves and tables on 2026-12-31 (PC script G3 and its own two target forms), and off the list: the steel design's displacement and
period targets go into the .sdb where SAP2000's own form puts them, and are never sent through its table, which damages the open model; the rebar diagram's two
range colours are two places (SAP2000's export gives the first for both); Chinese 2010's ColDesign is the one word SAP2000 has, "Appendix E"; Chinese 2018 steel's
FictShear and ElemType came back in SAP2000's own words; an area whose edges cross is taken off, as SAP2000 does, and the save says so; a lane's span choice is given
by the Run, as SAP2000 turns it off when it opens any file (a real Run of 2026-12-31: No after opening, Yes and 1/5 after the Run, in the run copy too); TCVN 9386's vertical values are SAP2000's own, as in its form; and a joint has no target of its own to
type, as in SAP2000's form. A target whose Active is No is SAP2000's own too, for a displacement and a period (its own call and export, 2026-12-31). The stage
number of Modify Undeformed Geometry is at the place SAP2000 saves it (stage 2 given through its own call, 2026-12-31), though its export does not name it. The requests of concrete
shell design are SAP2000's own records, their notes among them: it opened the Engine's two, and saved them again with both notes.

| What | Built from | What a save would show |
| --- | --- | --- |
| A field of something the model has changed alone, where no save shows that one field changed (the save names each one) | SAP2000 opened, kept and listed 446 of them: 182 on 2026-12-24 (NP5) and 264 on 2026-12-31 (NPQ13), every one that our files have and one place holds. A named release's other ends and a plane section's incompatible modes were corrected and kept too (NPQ14). Left are fields no file of ours has | The field changed in its form, OK, save |
| A tube's shear areas with a corner radius: the same as SAP2000's or within 0.01% on 729 of 926 values (463 tubes, 2027-01-01), up to about 0.5% off (one 1.1%, two with wholly round sides 2.4 and 2.7%) where the corner radius or the plate ends on one of its 100 slices, as the last digit of its own sums decides there. A channel's or an angle's with a fillet up to 3.2 and 6.6% (105 sections in cm, ft and inches, NPQ12), and up to half where a corner ends on a slice. An angle's plastic moduli with a fillet: SAP2000's own on 5,100 of 5,160 values (2,580 angles, 2027-01-02); up to 20% off on a few with a thick upright leg or a fillet of four chords or more, which are named | 161 tubes, 180 angles and 341 channels made by SAP2000 26.3 (2026-12-31), whose other values are the same; the Engine's Run has SAP2000 work it out itself before the analysis, so results are on SAP2000's own value | The rule SAP2000 has for these |
| SAP2000's design preferences: 1,532 of 1,570 have a place in the file. The rest are of codes SAP2000 does not take or list, and the Engine does not offer them. Every one of the listed codes is proven. Proven for the 72 codes SAP2000 takes: every one the save's note does not name. Those it names are at the place a sister edition, ETABS 23.2 or the order of the record gives | SAP2000's own saves with every item given a value of its own through its tables (DS00 to DS94 and DSA1 to DSC2, `Seeds/design-places-sap2000.txt`; its `near` lines are the unproven ones): 4,819 values read as SAP2000 says them, none different. AASHTO Concrete 07 and the steel AASHTO LRFD 2007 and 2020 lose what is typed in their tables, so only their starting values are checked. Scripts D9 and D9B (2026-12-31) put each item through SAP2000's design API and tables: 124 saves, 131,503 values of preferences and overwrites, none different (test `CPM_SAP_D9`). ACI 350-20's shell had its shear check and durability in each other's place until D9B | Each `near` line's item changed in SAP2000, saved |
| A SAP2000 frame's design overwrites: 2,605 of 2,682 have a place in the file. The rest are of such codes too, or SAP2000 loses them itself (ACI 350-20's concrete shell). Every one of the listed codes is proven; the Italian steel codes' C1, C2, C3 option, which SAP2000's own table drops when it is typed there, is read by SAP2000 where the Engine writes it (D9C, 2026-12-31). Proven for the same codes: every one the save's note does not name. Those it names are at a sister edition's or ETABS 23.2's place | The same saves: the Engine writes every steel and aluminum record and three codes' cold formed ones the same as SAP2000, byte for byte; the concrete ones but for the torsion cover, which SAP2000 works out from the section, and Eurocode 3's cold formed but for two such numbers. AA 2015's and AA 2020's K1, B1 and B2 were at another item's place until D9 showed theirs (2026-12-31); a record the Engine writes is now SAP2000's, byte for byte. The frame types between the shown ones are ETABS 23.2's for the same code | Each `near` line's item changed in SAP2000, saved |

SAP2000 26.3 takes only a linear static case as a hyperstatic case's base: its own SetBaseCase refused the nonlinear static NL1
(C1m), so the Engine refuses it too, with that reason.

A history in the frequency domain (2026-12-31): interpolated damping, the time step adjustment (None, Increase and Decrease, the only
words SAP2000 26.3 takes), soil profiles and soil-structure interaction are SAP2000's own: taken out of its files (CK3-damping, -adjust,
-profiles, -soil) and put back by the Engine, the records are the same. SAP2000's table import keeps one wave composition ratio at
frequency 0, with equal shares, whatever is typed; the Engine writes the ratios typed for each frequency into the file, and SAP2000 opened
it, listed both ratios and saved every record of it the same (CK4-ssi). SAP2000's own table of the response interpolation names the case
and none of its values, whatever they are. SAP2000 26.3's own Load Case form shows none of the soil-structure interaction, in any of the three
cases of CK4-ssi (pictures of 2026-12-31): only Hysteretic Damping and Integration Parameters. So the Engine's form offers what SAP2000's
does; a case whose file already has the interaction keeps it, and shows it so that nothing is changed unseen.

Proven on 2026-12-23 by SAP2000 26.3 opening 49 files the Engine wrote and saving them again (NP4, one kind a file). 37 came back with
the same records. In ten SAP2000 only filled in or put in order what is its own: an axis of a new system that has no grid line gets one
at 0 without a name, and the system its plan lines; a steady state case solved directly gets the first modal case; HL-93K becomes a
general vehicle; a lane's Discretize by span, which the Engine gives a new lane as SAP2000's import does, is turned off as it opens the file (the Engine's Run puts it on again); a reference
line's elevation goes before the grid lines'. Two were wrong and are put right: a combination inside a combination inside a third
(A07), and HL-93S, which is for every response (A01). So these are off the list: a distributed load taken off a frame, a vehicle class
and a cable deleted, a gravity load in any pattern, a combination made SRSS, given frequencies in a steady state case, new constraints
of the eight kinds and in another system, a diaphragm's axis changed, a reference line changed, hidden or in another system, a
Cartesian system moved and turned. A number SAP2000 only keeps (a vehicle's loads, a section's torsion constant) is not proven by this.

A reference line in another system (C14) was the one file SAP2000 did not open. Its elevation named a second line where there was one, and
the new system had no plan lines. Both are now written as SAP2000's own (DD2), and SAP2000 opened the new file, with A07 and A01 written
again, and kept every record. A system with no X, Y or Z line, or a cylindrical one, is made as SAP2000 26.3 makes it (CK3-ref-none, -cyl,
-cyl-none, 2026-12-31, the same records): an axis without lines gets one at 0 without a name, and the line's drawing points stand in the
global system. SAP2000 opened and saved the Engine's own files of all three, and of a cylindrical system of three angles (CK4, 2026-12-31):
every row of every table is the same, 0 different.

## SAP2000: proven on 2026-12-31

SAP2000 26.3 made each change itself, in its forms, its tables or its API, or opened the Engine's file and saved it again; the Engine made the same change in the
same file. The two were then laid side by side, record by record. These left the lists above and the save no longer calls them "not proven"
(the saves are in the project files, `one-check/results`, NPQ to NPQ6 and CLICKS):

| What | Proof |
| --- | --- |
| Bracing of a concrete frame | U01: the same record |
| The automatic combinations of Concrete, Aluminum and Cold Formed design | Q06: SAP2000's numbers for the last two are 7 and 8, not 3 and 4 as the Engine had them: corrected |
| The process of its own and the number of parallel cores | Q07 |
| HL-93K, HL-93M, HL-93S, P5 to P13 and Hn-44 vehicles | V05 and Q01: the loads SAP2000 worked out itself. The Engine's heads and lengths were corrected to them |
| A pipe and a tee in a file with no steel section | Q03 |
| A steel's strain hardening and acceptance strains | Q09 |
| A concrete's lightweight factor and hysteresis | U03 |
| A link property deleted before one a panel zone uses | Q10 |
| A joint deleted before ones with a mass, springs or a panel zone | R03 |
| An area section made layered, one thickness again, plane or asolid | R05: the layers' rows go with the layered type: corrected |
| A tendon's prestress taken off | T02 |
| A link's terms between two directions; a link's axes by two joints or about its own centre | T06 |
| A section cut's axes by two joints and by a vector | T07. The place numbers SAP2000 leaves behind of joints no longer used are not copied |
| A Z grid line deleted | T08 |
| One of several hinges moved, changed or taken off | T01 |
| Cables by straight frames, shorter and longer than the chord, by six ways of giving the shape | T05: lengths within 1e-7 |
| Eurocode 8-2004's vertical function | V02 |
| A Chinese 2010 wind's three building switches and a circular building | V03 |
| Fillets of other radii than 14 mm, in metres, millimetres and inches | Q02, R02, Q04: areas, inertias and torsion constants the same. In millimetres and inches the Engine's were up to 0.4% off: corrected. What is still off is in the sections' list above |
| A solid's gravity and surface pressure loads | 16-solid. A file with one did not open in the Engine: corrected |
| Named sets of load cases to run | 06-named. A file with one did not open in the Engine: corrected. The Engine saves its own there now, in place of on this PC. Its two choices, when the analysis window and the messages are shown, are kept as SAP2000 keeps them (NSET1, 2027-01-02: never, after 10 seconds, always; always, if errors or warnings, only if errors) |
| Cold formed Eurocode 3's overwrite MemberBucklingInteractionEquation | W-MOF2 to W-MOF6: each word |
| Export > AutoCAD .dxf: links, tendons and a plan | 11-3d and 11-plan: every line and point of SAP2000's is in ours |
| Export > SASSI House: solids of two materials | 12-0 and SF1d: byte for byte |
| New Model from an Existing File | 13-new: every material, section, load pattern and case the same, the moving cases without their lanes. Two differences are left on purpose: the Engine keeps the first grid line each way (SAP2000's Blank has none), and drops constraints, which SAP2000 keeps |
| Modify Undeformed Geometry | 10-geo and O-pp-undeformed: read, written and kept |
| A joint pattern deleted before one that joints have values of | G02: the Engine's file, opened and saved by SAP2000 (as the F files below) |
| The number of modes of the modal case; memory-mapped files No; the design groups; another kind of hardening | F02, F04, F09, F06 to F08: kept as written |
| Snow, Temperature and Roof Live load patterns with their cases | F03: kept, but SAP2000 gave the Temperature case the design action Short-Term Composite where the Engine had Other: corrected |
| A design code changed: steel, concrete and cold formed, by a known record and by the name alone | F10 to F13: every setting of the new code the same as the Engine reads it |
| ACI 318-19 design overwrites changed and cleared | F15 and F16 |
| A constraint deleted while auto wind and seismic loads name it beside others | Q11: the winds, the user loads and the joints the same. SAP2000 leaves the deleted diaphragm's eccentricity in the list and shows it under the next one, which then has two; in the Engine it goes with its diaphragm |
| A shear hinge on frames of other lengths; a compression hinge on a short column | NPQ8 H1 and H2: SAP2000's own hinges on frames of 1 to 8 m, yield forces and displacements the same |
| A moment curvature hinge with yield displacement | NPQ8 H3b: SAP2000 makes the frame's own hinge one of rotation, the curvature times the hinge length. The Engine's was ten times off: corrected |
| "No load drop" with a parametric concrete hinge and with an interacting hinge of an angle of 40; an angle added to a hinge property that frames have | NPQ8 D1 and D2: the same records. The last was refused: corrected |
| Automatic hinges of ASCE 41-17's typed demand, spacing and ratio, and of Caltrans's number of curves | NPQ8 A1 and A2: the same values. A second automatic hinge with typed values was refused: corrected |
| Four of Sumitomo's damper models (SR4008, SR4015, SR4020, SR4025) | NPQ8 S1: the same record |
| HSn-44, HSn-44L, Hn-44L and AML vehicles, and Hn-44, HSn-44, HL-93K and P13 at other scales | NPQ8 V1: the same loads. The lane loads of the first ones and AML were lost on reading: corrected |
| An object of a drawn foundation deleted | NPQ8 F1: SAP2000 keeps its entry with place 0, where the Engine took the entry out: corrected |
| An area's loads in its own axes, in another coordinate system and projected; a second uniform load in one pattern; joint, frame gravity, point and line loads and ground displacements in another system | NPQ8 L1: the same records. The first area load of a model without one was refused: corrected |

What SAP2000 26.3 itself does not keep or offer, so that no save can show it. The Engine keeps or says these as before:

| What | What SAP2000 does |
| --- | --- |
| ACI 350-20's twelve concrete shell overwrites | Set in its own form they are neither in its .sdb nor in its export (02-shell). Its table took none and gave no message |
| IRC 112's Phief | Lost at its own save (DS81) |
| Concrete by Eurocode 2-2023 | One number for both editions; its export gives both tables |
| Bezier Child and BSpline Child points of a reference line | Refused in its table (V04); a file with one is saved with points of the ordinary kind (T03) |
| A floor vibration set that is not Active | Its table has no such field |
| Moving Load Case Results Saved | No table of it (T09) |
| Unticked "span" of a lane | SAP2000 turns the choice off as it opens a file; the Engine's Run gives it through its table |

### SAP2000: frames divided and reversed (2027-01-01)

The 68 edits that were refused are proven: SAP2000 26.3 opened, saved and ran them, and its own divide and join share the loads the same way. Left:

| What | Built from | What would prove it |
| --- | --- | --- |
| A reversed SAP2000 frame's loads in its local directions, and those of a column | SAP2000's own Assign > Frame > Reverse Connectivity of three beams, with "Keep Assigns in Same Global Orientation" (R1, 2027-01-01): releases, end offsets and hinges change ends, and a trapezoid load stays where it stands. A point load is taken to do the same; its size and direction are kept here for the local directions too | The same click on a beam with a load in local 3 and on a column |

## SAP2000's concrete rebar and steel joists (.SDB)

Proven on 2026-12-23 by SAP2000 26.3's own saves (DC, DC2, DJ, P1), byte for byte: a column's bars along the sides or in a circle,
with ties or a spiral, on a rectangle, a circle and a trapezoid; a beam's covers and four areas on a rectangle,
a circle and a trapezoid; the two joist types. J1, J1b and J2 give
the same values for a joist changed, one deleted and that circle and trapezoid; a changed joist differs only in what SAP2000 leaves behind or works out itself
(the old capacity rows, unused spans, the weight over the density).
SAP2000 itself refuses a column's rebar on a tube, a pipe and a tee, and bars along the sides of a round column; it gives bars along the
sides ties when a spiral is asked, and reads any joist type but Standard and Envelope as Envelope. The Engine does the same.

Nothing of it is left to prove: a joist in a file with concrete sections only is as SAP2000 saved one (NPQ10C J3, 2026-12-31).

## SAP2000's small area and frame assigns (.SDB)

Proven on 2026-12-23 by SAP2000 26.3's own saves (Q1h to Q1o, Q3e, Q3f), byte for byte: an area's added mass, material temperature, thickness and
joint offsets corner by corner, automatic mesh by number or by size, edge constraint and creep rebar ratio; a frame's material temperature and
creep rebar ratio.

A thickness by joint pattern is proven too: SAP2000 26.3 opened the Engine's file and kept it (O-thick-pattern, 2026-12-31).

## SAP2000 values set through another one (.SDB)

Some values SAP2000's forms have no box for, or only beside a choice. The Engine sets them the way SAP2000's user does and the save says what
else changed (Ahmed 2026-12-24). SAP2000 26.3 opened the Engine's files of these on 2026-12-31 (NPQ2), saved them and exported each as given: a
load case started from a linear static case (its nonlinear copy), a vehicle's class with a factor, a shell section's material angle (17 and -31), an
X grid line's bubble at the start, a joint made special, and the automatic combinations of steel and of concrete turned off.
Output stations by the other rule are proven too, each way (NPQ12, 2026-12-31).

A shear modulus typed gives Poisson's ratio, the Von Mises yield stress the material's own strength, and a load's distance along the frame its
relative distance: values proven on their own.

## SAP2000 26.3's own file (.SDB): frame sections

Compared with 13 fillet sections of SAP2000's save DA (2026-12-23), its trapezoid DC-Z1, 14 of P22g, and its API's 40 fillet sections and 40 trapezoids.
Area, inertias, moduli, radii, and an I's torsion and warping constants are SAP2000's own on all of them.

| What | Built from | What a save would show |
| --- | --- | --- |
| The torsion constant of a section drawn in SAP2000's Section Designer with curved sides or turned by an odd angle | SAP2000's own mesh is found (2027-01-01): plates, rectangles and polygons turned 0, 20, 45 and 90 degrees and double angles turned 0, 45 and 90 are its own to the last digits (NPQ10, NPQ12); a double angle at 20 is 0.001% off, tubes turned within 0.03% (SECVAL V09), sectors and segments within 0.003%. A steel I in concrete is its own to the last digits too, in torsion and shear areas (W-MIX of SDRUN), as are a double angle's shear areas. In a Run SAP2000 works a drawn section's values out itself | How it joins mesh lines that fall within about a hundredth of an element |
| A trapezoid's torsion constant where its slope, its narrow side or its rows are a whole number of elements (to 9 digits), or where its two widths differ by 0.0202 to 0.0282 of an element | SAP2000's own rule, found 2027-01-01: equal on 424 of its 425 trapezoids. On such a size SAP2000's rounding decides on one element more: the one seen is 0.017% off. The Engine's Run has SAP2000 work it out itself before the analysis | SAP2000's rounding there |
| A steel I, tee, channel or angle whose fillet ends on one of the 100 lines SAP2000 slices the depth at: its shear area along 2 | SAP2000's outline rule, against 1,562 sections SAP2000 26.3 made (2026-12-31): up to 1.7% off on an I, 3% on a tee; on channels and angles the rule is known since 2027-01-02 where the end stands on the line or a last digit short of it (173 and 186 sections, every one), and only a last digit past it SAP2000's own value jumps by up to half; the Engine's Run has SAP2000 work it out itself before the analysis, so results are on SAP2000's own value | Nothing more: 166 channels show that the jump follows the last digit of SAP2000's own sums |
| A steel I with a fillet radius and flanges of two sizes: its shear area along 2 | The same rule: 38 of 218 over 0.1% off, 1.1% at most; the Engine's Run has SAP2000 work it out itself before the analysis, so results are on SAP2000's own value | How SAP2000 cuts the outline into triangles |

## SAP2000 26.3's cold formed sections (.SDB)

The eight shapes (C, Z, L, Hat, Box, Pipe, I and T) are written with SAP2000's own values: all 64 sections it made and saved on
2026-12-23 (DA: lips at 50 to 90 degrees, angles without lips, two flange widths) come out to 11 digits, but for this:

| What | Built from | What a save would show |
| --- | --- | --- |

### Load patterns, kept in the .SDB (run on Model-B, 2026-12-23)

| What | Built from | What a save would show |
| --- | --- | --- |

### Definitions SAP2000 has and no save used until 2026-12-31

SAP2000 26.3 saved nearly all of them on Ahmed's PC on 2026-12-31 (files MD, UG and MD2), and the Engine reads every one of those files as SAP2000
exports it. They are now in the .SDB itself, at SAP2000's own places. SAP2000 26.3 opened four files the Engine wrote with them into two
real models and saved each again (2026-12-31, `one-check/results/WD`, project files): every table the Engine reads is the same after SAP2000's save, and where SAP2000's
export lists a value it is the one the Engine wrote. Modify Undeformed Geometry was opened and kept as written too (O-pp-undeformed, 2026-12-31).
The plot function sets it opened and kept in the night of 2026-12-31. They are: time dependence of a concrete by code, its three effects, factors and creep
terms; a tendon's relaxation; soil materials; reference line curves in plan and in elevation; fireproofing; a frame's nonprismatic parameters (kept in the file; the export did not list them for a frame of a plain section) and
nonprismatic sections; the Virtual Work, Database Tables, Plot Function and Response Spectrum named sets; and
Analyze > Modify Undeformed Geometry, with a target or a mode. A mode's shape is scaled by the largest displacement of any joint in the direction chosen,
the Resultant one too (0.123 asked, 0.03898773 the largest: every joint moved 3.1548 times its own).

**In the .SDB, at a place known by its default, its unit or the order of a list, not by a save** (the save's note says "not proven"):

| What | What would show it |
| --- | --- |
| General reference lines: where SAP2000 starts a Highway Curve that is not at the second plan point (taken as the point before it; the corner itself is passed by, as in SAP2000's own points, the first of them not a number); where the plan line is longer than the elevation's, the end drawn at height 0 and the height of the extra elevation point, seen with last heights of 0 and 1 only; a Highway Curve in elevation given a radius | The twelve saves of one line of each kind: the same point for point, circular arcs too since 2027-01-01 (SAP2000's rule for how many points, seen on four arcs), and the Highway Curve in plan with SAP2000's own points, wrong as they are (Ahmed 2027-01-01) | One save of a line with a Highway Curve at its third point, and with an elevation that ends short of the plan at a height of 3 |

**Still beside the file** (`<name>.sdb.not-proven.json`): only a value whose word no save showed. The Engine's Run puts these in through SAP2000's own
tables before the analysis and reads them back. The last definition kept there, the Pushover named set, is in the .SDB since SAP2000 saved one of each kind for a case pushed to a
displacement, and opened and kept the Engine's own (NPQ15 and NPQ16, 2026-12-31).

The form of **Analyze > Modify Undeformed Geometry** is laid out as SAP2000 26.3's (pictures of 2026-12-31), with its directions and its selected joints only.
No save has the change made for some joints or for two of the three directions: the joints left out keep their own place in the file, and the directions are
SAP2000's three on/off values. It moves the joints in the .SDB itself, by the displacements the program worked out. The Run therefore analyses the moved
joints and need not put the targets in; SAP2000 asks that its target fields not be set in its tables, so the Run does not, and says so.

## SAFE forms built without a picture or a save

Ahmed 2026-12-23: the last 15 of SAFE 20.1's 127 forms are built from the best evidence, so OK works in every one, and are
**not checked against a picture of what they make**. They are not counted as identical (112 of 127 are). The evidence is
Ehab's pictures of the forms themselves, ETABS's form and table of the same thing, SAFE's own table fields, and CSI's public
SAFE help (docs.csiamerica.com, Slab Property Data, Quick Tendon Layout, Structural Geometry).

| Form | What the Engine does on OK | What is not known |
| --- | --- | --- |
| New Model: Flat Slab | The floor on the Model Datum story, columns below and above | Where SAFE puts the floor, drop panels and columns |
| New Model: Flat Slab, Add P/T (P/T Data ...) | Tendons in Layer A along X and Layer B along Y, banded over the grid lines or distributed, high over the inner grid lines and at mid depth at the edges; strands from the self load balancing ratio within the precompression limits | The template's own form was never pictured, nor its strand rule and its list of Tendon Property (Tendon1 here). Its band of five tendons, profiles, jacking end and starting values are ETABS 23.2's Quick Tendon Layout's (Edit > Add/Edit Tendons, Q1 of 2026-12-31), which has one strip without columns: not proven are the strands over columns and the words of the two CGS boxes, which CSI's help page does not have. "Add Partial Tendons if Needed" is greyed |
| ETABS's New Model and Add to Model from Template: Flat Slab, Add P/T | The same form and tendons as SAFE's, on every floor the template makes | The same. Greyed in the picture, which is of ETABS Plus; tendons are ETABS Ultimate's |
| ETABS's New Model and Add to Model from Template: Steel Deck, Special Moment Beams | Specify Type... is the assign form Moment Frame Beam Connection Type, as ETABS 23.2 opens it (2026-12-31); every beam of the moment frames gets the type, none with no type picked; saved in the .EDB as ETABS keeps all eleven kinds | Which beams is proven for Perimeter and Intersecting frames (SMB1 and SMB2, 2027-01-02: place, section, type and releases of all 29 frames equal). The .e2k does not say the end or the SidePlate's kind, ETABS's own neither: a model from an .e2k alone is read as Both Ends and PLUS SMF (R=8). In an ETABS 20 file only Reduced Beam Section, I-End Only is proven |
| New Model: Flat Slab with Perimeter Beams, Waffle Slab, Two Way or Ribbed Slab, Steel Deck | As the Flat Slab | The same |
| New Model: Single Footing, Combined Footing | One slab the edge distances about its load or loads, the first at the first grid crossing; an area spring with the Subgrade Modulus; the point loads with their size | Where SAFE puts the footing on the grid |
| New Model: Base Mat | A slab a bay to the edge distances outside the outer grid lines, one area spring, the typical loads at every crossing | The same; one slab or one a bay |
| Drop Panel and Column Capital Dimensions | Kept as ETABS 23.2's fields Column Drop Panel?, Automatic Drop Panel Column 2-Axis and 3-Axis, Column Drop Panel Slab Property, and Column Capital 2-Axis, 3-Axis and Height | The capital's field names in the .f2k |
| Beam Design Property and Rebar Data | Bar materials and covers go into the section's rebar; the flange is kept as Flange Dimension Option, Flange Width, Slab Depth | The words of the second and third flange option in the .f2k; the shape number of a concrete L in the .FDB |
| Beam Design Overwrites | Kept as Concrete Slab Design Overwrites - Beam Based; with several beams it opens with the first one's and OK gives them all the same | The table's name and fields in the .f2k; what SAFE shows for beams that differ |
| Floor Cracking Analysis Parameters | Kept as fields of the nonlinear static case | The fields' names |
| Slab Property Data, Orthotropic | Effective thickness in local 1, local 2 and for twist, kept with the slab's row | The three labels as SAFE shows them, the fields |
| Load Case Data: mass source, results saved and the number of states, the nonlinear parameters, a staged case's geometric nonlinearity and results, automatic shifting, a Ritz load's target ratio | Since 2027-01-01 written into the .FDB, at the places where every file looked at holds the form's own defaults, and an ETABS pushover its 40 and 200 states; the save names each as not proven | One case of each kind changed in SAFE and saved |
| Load Case Data: design load type, a Ritz load's static correction and most cycles, mass source Previous | No place for them is known in the .FDB, so they are kept beside it, come back on opening and go in the .f2k on the case's row; the save says so | The same saved file |
| Advanced Modeling Options | Kept as SAFE's own table Analysis Modeling Options | 2D Plate's place in the .FDB |
| Line Spring Property Data | Vertical is local 2 and Rotational is about local 1, both written into the .FDB | Which local axis SAFE calls Vertical |
| Frame and Shell Load Assignment - Temperature | A different top and bottom is their average with the gradient (top - bottom) / depth; Add to Existing sums into one load | The gradient's sign and record; one record or two after Add to Existing |

What the .FDB has no known record for (a hyperstatic case's three points, Chinese 2010's MinNegRRatio and MinPosRRatio, the Load Case Data above) stays with the Engine: in the .f2k, and in a file beside the .FDB
(`<name>.FDB.not-proven.json`, Core `SafeKept`), which opens with it again while the .FDB
is the one the Engine saved; changed since, the values are copied to `<name>.FDB.not-proven.aside.json` and the open says so. Every save names these items and says to set
them in SAFE before relying on them. The .f2k tables of line springs and temperatures use the field names of SAFE's area
springs and ETABS's temperature tables; no .f2k of SAFE's with one is at hand.

## SAFE 22.7's own file (.FDB)

SAFE 22.7 keeps 230 of its 233 records as ETABS 22.7 does, and the other three (frames, areas, groups) without a few zeros that
ETABS 23.2 added, so ETABS's steps are written into its file. No save of SAFE 22.7 shows any of them: the save names every change
it makes in such a file as not proven, except those SAFE 22.7 was seen to make. What to look at first when someone opens one:

| What | Built from | What a save would show |
| --- | --- | --- |
| New beams and columns | ETABS's new frame: automatic end offsets, insertion point 8 (beams) and 10 (columns), one station every 0.5 m | One of each drawn in SAFE 22.7 |
| New floors, walls, openings, mats and footings, decks | ETABS's saves | One of each |
| The first modal case; the loads of a deleted load pattern | ETABS's Modal of a new model; SAFE 20.1's delete of a used pattern | One of each |
| A temperature with a gradient on a beam or column | ETABS's Frame temperature record: the number after the temperature | One beam with 20 at the top and 10 at the bottom |
| Output stations of a copied frame other than three or every 0.5 m | ETABS 23.2's save of a beam with at least 5 | One beam and one column with each |
| A concrete circle | Six circles of a real model saved by ETABS 22.7, 0.8 to 1.5 m | A circle made in SAFE 22.7 |
| A wall reversed; a wall property's thickness or modelling type changed | ETABS 23.2's G03 and E6 for the wall; the thicknesses a new wall property gets for the property | Reverse Wall Local 3 Axis on one wall, and one wall property made thicker, in SAFE 22.7 |
| Slab rebar, tendons, punching overwrites, slab design preferences and design code, cracking options | SAFE 20.1's own saves, at the places SAFE 22.7's record has them | The same made in SAFE 22.7 |
| SRSS and absolute add combinations | SAFE 20.1's saves | One of each |
| A hyperstatic case on Restraints, or of a scale other than 1 | SAFE 20.1's saves (Springs is as SAFE 20.1 and ETABS 23.2 keep it) | One of each |
| SAFE 20.1 and 22.7: a material, frame section, slab or wall property, load pattern, load case, combination, tendon section or spring property renamed while something uses it | The record's Name alone changes, its GUID and place kept, as SAFE 20.1's Group Definitions form renamed a group (group-rename-form.FDB). SAFE names each by its place in its list; no other text of the two real files names one, but for the two materials of SAFE 22.7's Autodesk exchange settings, which follow. A load case's DesignName is left as it is | One slab property, one column section and one load case renamed in SAFE's own forms, saved |

## ETABS's design results in the Engine

Every design value the Engine shows is read from ETABS's own design tables; none is worked out here. Held against ETABS 23.2
value by value on 2026-12-24, on a small model (64 frames, 12 walls and floors): 25 design tables, 0 different. They are steel
frames (AISC 360-16), concrete beams, columns and joints (ACI 318-19), composite beams and filled composite columns (AISC
360-16), steel joists (SJI 2010), piers and spandrels (ACI 318-19). Again on 2026-12-30, with the slab design: 29 tables, 34,898
values, 0 different, punching shear (40 rows) among them. And with design strips: 34 tables, 45,353 values, 0
different, the strips' flexure and shear among them. The same day, concrete shells with a design request (Eurocode 2-2004, 454
rows), encased composite columns, masonry walls (ACI 530-11) and composite walls (AISC 360-22): 0 different.

Every kind of ETABS design is proven on a large model too (2026-12-31): concrete frames on 1,721 frames and 1,073 areas (11 tables,
2,651,005 values), and every kind, concrete shells among them, on a scratch model of 1,024 frames and 192 areas (35 tables, 873,958
values): 0 different.

Steel connections (2026-12-31): ETABS gives this design in no table, API call or .e2k, so it is read from the model ETABS saves. The number
kept is the largest D/C ratio: that of CSI's own report in its AISC 360-22 examples 001 to 004 designed by ETABS 23.2 (0.680, 0.870, 0.848,
1.014), and the 0.905 of ETABS's own form for the base plate of example 005 (CSI's older report has a larger plate and 0.860). Four Runs of the
Engine ended with every connection in the results: 48 on a small model, and examples 001, 004 and 005 with the ratios ETABS shows.

SAFE's slab, strip, punching and beam design results are read from SAFE's own design tables in the same way, and all say "not proven":
no designed SAFE file was seen yet. The Engine asks for the slab and punching tables even where SAFE lists them as empty, as ETABS
does with punching. What would show it: SAFE's own flat slab and
post-tensioned examples designed by `scripts/check-safe-results.ps1`, which exports every design table ([SAFE-ONE-CHECK.md](SAFE-ONE-CHECK.md)).

SAFE designs a slab by strips or by finite elements. The second gives contours on the slab; ETABS's list of tables has none of
them, and SAFE's own list after a design was not seen. Since 2027-01-01 Display > Slab Design > Finite Element Based draws them from whichever slab
design table gives reinforcing at the joints of the elements: it is known by its columns (joint, area, and areas of steel by face and direction), not by
a name, its areas taken per unit width in the model's units. With no such table nothing is drawn and the form says so; no number is made up. Tried on a made-up
table only. What would show it: the list of tables of one SAFE model designed by finite elements.

## SAP2000's design results in the Engine

Read from SAP2000's own design tables; none is worked out here. Every table was read again from SAP2000 26.3 after an Engine Run and held against the results value
by value. 2026-12-24: 54,090 values of concrete columns, steel, aluminum and cold formed frames, 0 different. 2026-12-31: concrete beams and joints, crack widths,
concrete shells with reinforcement (768 rows with bars), steel continuity and doubler plates, beam/column ratios, beam shear, brace forces, decision parameters and deflection
checks, by AISC 360-16 and ACI 318-19 (14 tables, 121,874 values) and by EN 1993-1-1:2005 and Eurocode 2-2004 (13 tables, 105,841 values), 0 different. SAP2000 gives rows
of joints and beam/column ratios only for a model with an earthquake load pattern, and of crack widths only for a combination of type Crack Width; ACI 318-19 has no crack width table.
What the first seconds of a Run show for the automatic design combinations is worked out before SAP2000 defines them anew for the design; the results at the end are SAP2000's.

## Thick slabs and walls shown right after a Run

Proven on 2026-12-24, 1e-12 of the largest, on SAP2000 26.3's own numbers:

- `samples/solved-s5-thick.zip`, six square thick shells, a floor and two walls (dead, live, sideways, temperature): forces,
  stresses, strains and joint forces.
- `samples/solved-ts1.zip`, 22 loose thick shells whose corners are moved one at a time: square, long, skew, warped and with three
  corners, other concretes, thin and thick, a bending thickness of its own, every stiffness modifier and turned axes: forces,
  joint forces, stresses and strains.

And in ETABS 23.2 itself: a Run of a small model with thick slabs, every call the same as ETABS's, modes too.

Not shown by any model yet: SAFE's own numbers. The run sets each kind of load case against the program first, so a wrong guess
there sends the call back to the program.

## SAFE's joint and member results shown right after a Run

**SAFE 20.1 is proven** on three small models Ehab made and analysed for it (2026-12-24, branch `ehab/safe20-own-saves`, `safe/saves/safe20/solved`):
a thick slab with skew elements on beams, columns and a wall, the same slab thin, and the slab on an area spring. Every row of all eight
calls is SAFE's own, for Dead, Live, Temp and the first mode. Two of them are tests now (`samples/solved-safe-thick.zip`, `solved-safe-soil.zip`).
So a SAFE 20.1 Run checks one load case of each kind, as ETABS and SAP2000 do. Learnt from them: SAFE 20.1 writes no end or edge fixities in its element
records; its `.Y$$` names the files in other words; a joint on an area spring has its reaction at a joint made under it (`~9~Link`); a slab free
to grow has only rounding left as its force under a temperature.

**SAFE 21, 22 and 23 are not proven.** The result index of a SAFE 23.1 run (`samples/safe231-result-index.zip`) reads as ETABS's; their element records have
not been seen. So there each call is set against SAFE's own numbers, row by row, before any of it is shown, and then every load case is, not one of each kind
(`SolvedResults.EachCase`); the modes are worked out too, once the first mode is found the same. Until a load case is checked the view says "not proven yet".
One that differs sends the whole call back to SAFE. Spectra and nonlinear cases (uplift, long term) are worked out as ETABS's are and held against SAFE's numbers the same way, since
2027-01-01; one that differs goes back to SAFE alone. The slabs of a case with a floor cracking analysis, or of one that starts from it, are read from SAFE: no file says what stiffness
each element was left with. A load case that gives
nothing but zeros in a call proves nothing of the others, so another is taken; a call that has only zeros in the first three is read from SAFE.

**Built from the nearest evidence, not seen in any SAFE file with these kinds in it** (Ahmed 2026-12-30: "build literally everything so that we
check once"):

| Kind | What it is built on | Until it is shown |
| --- | --- | --- |
| SAFE: end releases, partial fixity and rigid end zones of a beam or column, point loads and point moments on one | Proven in ETABS 23.2 and SAP2000 26.3 (PC check of 2026-12-30: ten portals, each beam with another kind of end, a load case for each kind of load, every row the program's own). SAFE writes the same kind of record | SAFE's request: its load cases are set against the program first; an element that differs is read from the program |
| Line springs | Expected as the area springs of `soil`: made joints under the slab with springs, so nothing new in the frame's or shell's record | A record not known has every load case checked, SAFE 20.1 too |
| Drop panels, stiff areas | Plain plates of another thickness | The same |
| Layered slabs, membranes, nonprismatic beams, sections with coupled axes (angles), orthotropic and anisotropic materials | ETABS 23.2's own numbers of each (RX7L, RX7N), SAP2000 26.3's for layers (2027-01-01) | A model with one of them has every load case set against SAFE's own numbers, SAFE 20.1 too; an element that differs is read from SAFE |
| Prestress | Tendons load the joints, so the slab's forces come from its displacements as for any load. What SAFE adds to a tendon's own elements is not known | The case is checked as the others are |
| SAFE's five load tables of a larger Run (joint force, area uniform, area and frame temperature, frame distributed) | The same as SAFE 20.1's own rows on the three models, value by value. The names SAFE's API gives their columns are known for the joint force only (SAFE 23.1) | In other units than the model's they are turned into the ones SAFE shows, proven on the three models (2027-01-01); only temperatures between °C and °F models are read from SAFE |
| SAFE's first results, shown while SAFE still gives its own (since 2027-01-01) | On `thick`, every value is SAFE 20.1's own. Strip forces are made as ETABS's are, and no SAFE table of them was seen | They say "not proven yet" and give way to SAFE's own |
| A large model | Forces of 60,000 thick shells in 0.2 s a load case, 60,000 frames in under 0.1 s, on made-up elements; how long SAFE itself takes to give them is not known | |

**Assumed, to be checked later** (Ahmed 2027-01-01: "for safe assume and we will check later"). These go out as they are built. None of them was seen right
in SAFE, and assuming them switches no check off:

| Assumed | Built from | What would prove it |
| --- | --- | --- |
| Joints, frames and slabs of SAFE 21, 22 and 23 | SAFE 20.1's proven reading, and the index of one SAFE 23.1 run | The results check below on one of those versions. Every load case is held against SAFE's own numbers in the Run until then |
| Strip forces, punching, slab and beam design | SAFE's own design tables, taken to have ETABS 23.2's columns | One designed SAFE model |
| Layered, ribbed and waffle slabs, prestress | Worked out as ETABS's and SAP2000's are, and checked load case by load case in the Run | One slab of each kind, and one with tendons |
| Uplift and long term cases, spectra | Worked out as ETABS's are, and checked case by case in the Run; slabs of a case that cracks are read from SAFE | One case of each |

**What would prove all of it, in one visit:** Help > Run the results check for SAFE, on any PC with SAFE 20 to 23 (`scripts/check-safe-results.ps1`), with the design results in the
same run. What it builds, keeps and sends back, and how each part is checked here, is in [SAFE-ONE-CHECK.md](SAFE-ONE-CHECK.md).

An Engine Run of a larger SAFE model also shows it: `results read trace.txt` beside the run copy says for each call and load case
whether it was the same, and by which element it was not.

## Load cases of several steps, step by step, in ETABS and SAP2000

Proven on 2026-12-31 on one building of ETABS 23.2 (a wind of 12 directions, a seismic load of 6, and its plain load cases), every value of ETABS's own tables, none different:
joints, reactions, frames, shells (about 990,000 values), base reactions, piers, walls, story forces, story drifts, joint drifts, largest over average drifts and displacements,
the displacements of the diaphragms' centres of mass and their drifts. The tables are named "... (Step by Step)", and the Engine offers each step as "case · Step n". A run shows a
step's rows only where the plain rows and the largest and smallest made the same way are the program's own, and otherwise says which table has none.

SAP2000's multi-step static load cases, proven on 2027-01-01 on one small model of SAP2000 26.3 (RS7: one of four steps and one of two, each load with its own start, staying on or not): every
step of joints, reactions, frames (fifteen with hinges), shells, base reactions and a section cut by a group, and two combinations of them (16,460 values, none different).

| What is not proven | Why | What would prove it |
| --- | --- | --- |
| Section cuts step by step in a wind of several directions | The same sum for each step gives ETABS's own rows of a time history (1,010 rows of ten cuts, RS9B) and of three nonlinear cases (16 rows, ES3), none different (2027-01-01). A wind's are made the same way; its largest and smallest, and an earthquake's of several steps, are ETABS's (W78t, 2027-01-02) | The steps themselves of a wind of several directions |
| A section cut by a group that holds a frame with both ends, or an area with three corners or more, cut by the mesh in between; in SAP2000 also an area with one edge cut by the mesh | Left to the program: whether the joints in between count has not been seen. In ETABS those along one edge do (CUA and CUB of W78t, all 25 load cases, 2027-01-02) | One group cut of each kind |
| SAP2000's wave loads, step by step | Can't be proven here: waves need a SAP2000 Ultimate licence, and the PC has Plus. Their results are read from SAP2000 | A PC with SAP2000 Ultimate: one small model with a wave, run there, and its files and tables sent |
| ETABS's fast nonlinear time histories (FNA: a nonlinear modal history, links or dampers), step by step | Can't be proven here: they need a licence above Plus. The samples we have are all zero. Their results are read from ETABS | A PC with ETABS Advanced or Ultimate: one small model with a damper, run there, and its files and tables sent |
| ETABS's layered walls and slabs | Can't be proven here: ETABS analyses them with an Ultimate licence only (2027-01-01). Their forces and stresses are read from ETABS; the way ours are made for SAP2000's layered shells is not used for them | A PC with ETABS Ultimate: one small model with a wall and a slab of several layers, run once (one-check/rx/RX7.cs draws them) |
| SAFE's steps | No solved model of SAFE's with such a load case. Since 2027-01-01 they are made as ETABS's are, and shown only where the plain rows made the same way are SAFE's own | One solved model |

## A large ETABS model's results shown right after a Run

Proven on 2026-12-30 and 31 (Ahmed gave the PC for the night) on the large building of 4,787 joints, 1,721 frames, 1,073 areas and 109 load cases, in
ETABS 23.2: the joints', frames' and shells' results of every kind of load case it has, each held against ETABS's row by row; every call's modes for
60 elements spread over the model; a linear and an envelope combination of each, of the base reactions and of the story forces; the periods and masses;
after a design of its shear walls too, `Joint Drifts` made from the joint results (1,186 rows of Dead, a wind case of several steps, and a linear and an
envelope combination, each with and without such a case); and its concrete design, 2,651,005 values in 11 tables. Its wall design
tables too: the pier summary of two Runs was the same but for the last digit (704 rows, analysed again between them), its preferences and
overwrites the same, and on a scratch model of 1,216 objects every design table was the same cell by cell and the walls' tables the same read twice. A small model's modes have the joists' forces too, read from ETABS
at the end of the Run. On a large SAP2000 model 191 calls of load cases were the same. The first results were
on the model 230 seconds after the analysis ended, before the designs. Later on 2026-12-31 one combination of each kind (linear, envelope, absolute, SRSS,
range) of `Joint Drifts` and `Joint Design Reactions` was ETABS's own on a small model, and the five first tables of the large one (base reactions, periods,
masses, story drifts and their averages) had no row apart from ETABS's. Its whole Run of 2027-01-01 was then set against ETABS's tables value by value, none different:
every story and diaphragm drift and displacement of the load cases and all 497 combinations (207,322), the design forces of every beam, column and brace
(1,344,300 rows), the diaphragm forces of 77 load cases (558,429 rows), the joint design reactions of seven load cases and combinations, and the story
stiffness (but for shears under 0.0001 kN across the load, which are 0 here). What is left:

| What | What is known | What would prove it |
| --- | --- | --- |
| The first results shown before the program's own (`EarlyResults.cs`): once the program has answered its analysis, while it designs. Not sooner: on one Run of the large model, read from the moment the .LOG said complete, ETABS was still writing its `.Y` files, answered 1 and held no results (whether our reading was the cause is not proven) | Every table of them is the same as ETABS's on ten small models (one saved by ETABS 20.1, one by 22) and as SAP2000's on six. The Run after that one, with the early reading, had no such error | A few more Runs of large models |
| `Design Forces - Beams`, `- Columns` and `- Braces` after a Run (2027-01-01) | Made from the frame forces, as ETABS takes many minutes for each. All 80,276 rows of a small model with 28 combinations, and those of a second one, are the same as ETABS's (ACI 318-19, AISC 360-16), and so are the 1,344,300 rows of the large one. Live load beside snow, temperature and other loads, nonlinear cases with steps, composite beams and combinations two deep are held against RX2 of ETABS 23.2 (2027-01-01: 19 combinations, about 21,000 rows, all the same), and so are the members the live load bends up between their ends: each such place under a load or a crossing member is a support, and the spans between two supports are taken by turns (48 members in 3 combinations, and REF6's). So are crack width combinations with live load, composite beams beside a nonlinear case, and the choice Last Step (RX5 and RX6, 2027-01-01). A reducible live load (REF6 of ETABS 23.2, 2027-01-01: 69,466 rows of beams, columns and braces in concrete and steel, all the same): in a combination, a load case of a reducible live load is multiplied by the member's factor in the table Tributary Area and LLRF, and a combination in it that holds one is multiplied as a whole, its dead load too; a column in P only, a beam in all six forces, a brace in none. The choices Envelopes, Envelopes - All and Step-by-Step are proven with the same model. A factor of the engineer's own in a frame's design overwrites stands in for the program's, and with Application to Columns: All Forces/Components a column is reduced in all six forces (RX8 and RX9, 2027-01-01). Named and not given: the choice Last Step with a time history. |
| SAP2000's plane areas of three joints | SAP2000 26.3 stops at them with "Error in recovering Plane results" and gives no stresses; they are named and have no rows. Those of four joints beside them, and solids, are given and proven (RS6, 2027-01-01) | Nothing to prove until SAP2000 gives them |
| SAP2000's results of a direct integration time history | None: SAP2000 26.3 says it "Requires Advanced or higher license" (RS11, 2027-01-01), so they come from SAP2000 itself | One model with such a case run on a PC with that licence |
| SAP2000's smaller result tables, made from its own files since 2027-01-01 | Equal to SAP2000's own tables on six small models (RS2N, RS6, RS8, RS10, RS15, RS20): joint velocities and accelerations, absolute displacements, modal participation factors and load participation ratios, response spectrum modal information, soil pressure of areas on springs (simple ones, by a link property, on a slant, upright under a leaning area, and gaps on a slant in nonlinear and P-delta cases: RS26, 3,280 pressures), the load ratios of Ritz vectors that start from links, the energy of nonlinear static cases, and section cuts for the design of walls, spandrels and slabs. Links that yield and dampers spend no energy in SAP2000 Plus, which moves them by their straight stiffness (RS20); solids and planes spend none either (RS24, RS26); a run of a higher licence in which they do is left to SAP2000, as are energy by group where a model has planes and a shell spends some, hinge states (SAP2000 Plus has no hinge values to hold ours against), a spring on a slant in a P-delta case that goes on from another case, and the joints' five tables where they would take more than a third of the PC's memory. How far and how fast the ground goes is ours too where its function turns between two steps, starts late, is drawn out by a time factor or ends before the history does (RS15's LH3) | Hinge states, and energy spent by links: one pushover in SAP2000 Advanced or Ultimate. The others: nothing, they are SAP2000's own |
| SAP2000's solids of a model without frames in a nonlinear case; plane areas' joint forces in a linear case or modes that start from a nonlinear case without P-delta | The solids come from SAP2000 itself. The planes are ours, by the rule that is SAP2000's own for solids, frames and shells of RS19 (LU and MU, 2027-01-01): without P-delta nothing pulls sideways | A plane area in a linear case after a nonlinear one without P-delta |
| SAP2000's special members: an angle turned on its legs, a frame that changes along its length, a layered shell, a solid with several corners on one joint | Made here and SAP2000 26.3's own on RS17 and RS18 (2027-01-01; linear, nonlinear, P-delta and history cases), with property modifiers, insertion points, releases and end offsets on the angles; with modifiers, insertion points and rigid ends on the frames that change along their length (23 rigid end pieces of RS18 and RS19, at factors 0, 0.5, 0.9 and 1); with modifiers, area offsets, turned axes, three corners, four corners not in one plane, bars at any angle, nonlinear and idle layers (SAP2000 Plus takes both as straight ones, in nonlinear cases too), a section's own modifiers and layers that only stretch or only bend on the layered walls, with their strains and the stresses at their faces; plain shells' own modifiers and frames of two materials (RS19); orthotropic and anisotropic materials on thin, thick, membrane and layered shells and on frames, turned too, and such frames rigid at both ends or warmed (RS22, RS23, 125,832 values, 0 differ, P-delta too). ETABS 23.2's own frames that change along their length (several segments, rigid ends, releases, modifiers, meshed) and orthotropic walls, slabs and frames are made here too and equal its own in every linear case (RX7L, 2027-01-01). Still from the program itself, each named in the Run: in ETABS, anisotropic materials (ETABS 23.2 did not analyse the sample with one), membranes and layered shells; a warmed piece of two materials whose area changes by less than 1 part in 1000 at the end that the made section takes its number from, a piece whose bending stiffness changes along it by less than about 2 parts in 100 (SAP2000's own numbers lose digits there, up to 1 part in 1000), the stresses and strains of all shells in a time history when a layered one is warmed by any pattern (SAP2000 shows another pattern's warmth there) or, with layers that warmth stretches differently, in a nonlinear case, and a layered shell with nonlinear or idle layers in the nonlinear cases of a licence above Plus | Two materials with rigid ends: one turned round, and one with long ends, warmed. Nonlinear layers: a run of SAP2000 Advanced or Ultimate |
| A combination that adds two or more nonlinear static cases or time histories of several steps | SAP2000 adds them step by step (RS14, RS17, 2027-01-01), so its largest and smallest are not the sum of each one's, which ours were (nonlinear cases since 0.4.97, histories before). A Run makes the joints', frames' and shells' from the steps, once the program's own rows of the first such combination are the same as ours; where they are not, or a step is not in the files, and in the tables of sums and drifts, they are read from the program whole. ETABS adds time histories step by step too, but of nonlinear cases it adds each one's largest and each one's smallest, beside each other and beside a history (RX1 of ETABS 23.2, 2027-01-01: 10 combinations, base and joint reactions and piers, 16,080 values, all the same). Two histories together beside a nonlinear case are the same rule: the histories step by step, and the nonlinear case's largest and smallest added to each step (RX7M, 2027-01-01: two such sums, an envelope and an SRSS of the three, 4.3 million joint displacements, all the same). Such a combination inside another one, with a linear case beside it, too: the largest and smallest of ETABS's own table (8,868 values). Nonlinear histories have not been seen in ETABS | An ETABS Ultimate licence, for a nonlinear modal (FNA) history in one combination with another |
| Every kind of load on a frame, a shell or a joint, worked out from the run's files (2027-01-01) | Forces and moments along any axis, projected ones, temperature and its gradients, strains, deformations, target forces, pressures on faces and edges, each by joint pattern too, and a joint with axes of its own: the same as SAP2000 26.3's own numbers on a small model with each kind in a load pattern of its own (RSK2, 164 load cases; a test keeps it), and those ETABS has as ETABS 23.2's (RXK1). A shell's loads are proven on thick and thin shells, flat, triangular, warped and with uneven offsets, and on layered ones (RSK4, 24 shells; a test keeps it). Target forces in nonlinear cases and supports that move in a time history are SAP2000's own on RS26 (26.3, 2027-01-01: frames, joints and reactions, about 200,000 values, 0 differ), and so are a layered shell's warmth, strains and bending by joint pattern and the forces, stresses and strains inside plain shells so loaded, with the joint forces of those warmed or strained in their plane, one corner at a time, in linear and nonlinear cases (RS27, 26.3, 2027-01-01: 549,600 values, 0 differ; a test keeps part of it). So are, since 2027-01-02 (RS31, and RS18, RS19 and RS27 again, 26.3; a test keeps part of RS31): the joint forces of a thick shell bent by a temperature gradient or a given bending in nonlinear cases, pressure on the edges of a three-cornered plane area, and a layered shell's stresses and strains in a time history where it is warmed or strained. There SAP2000 lists the shell's first load of that kind with what the history has of the model's first load pattern, its second with the second, and so on: ours are the numbers SAP2000 lists; the shell's forces are not touched by it. Joints on area springs in a P-delta case that goes on from one without keep what its start gives (RS27's NV, all 1,008 reactions of its steps; about 0.2% off in ours up to 0.5.2); read from SAP2000 are those of a case two steps on from such a start, and where such a joint moves sideways but is held from turning. A frame whose section hardly changes keeps its first end's value of each property that changes by under 0.1% from one end of the element to the other, a bending stiffness by its root (21 cantilevers of RS31, to the last digit). Left to the program: such a frame whose bending root changes by 0.1% to 1% and that has a load put along it, where SAP2000's own rounding makes it up to 1 part in 1000 off | Nothing more: that rounding has no rule |
| Every kind of load on a solid and a plane area, worked out from the run's files (2027-01-01) | Pressure on each face and edge and in the pores, warmth and strains, each by joint pattern or not: SAP2000 26.3's own numbers in every load case of RSK2, RSK3 and RS25 (tests keep them), the last with patterns uneven over the element, in P-delta, a history and cases that start from P-delta, for solids and planes of turned materials. A pressure on the edge of a triangle is left to SAP2000, and so are the solids' tables of a P-delta case when a solid with two corners on one joint is warmed or strained: ours were up to 0.02% away | The edge of a triangle: SAP2000 gives no stresses for a plane of three joints |
| SAFE's members whose stiffness is offset from their joints (insertion points with the stiffness moved) | ETABS's own numbers are the same as ours in every static case and the modes (RX1, 2027-01-01), SAP2000's too (RS16); SAFE is taken to be as ETABS. A mirrored frame is ETABS's own too (RX1's QC1), a mirrored angle SAP2000's (RSM1) | A small SAFE model with such members, as RX1 |
| A wall or slab warmed where f11 or f22 alone has a modifier of 0, and every load case that moves a part nothing holds (100 times the model's size or more): read from ETABS or SAFE itself | ETABS lists a shear in the plane of the first that ours has not: the same amount at all four corners, two one way and two the other, in every such wall alike and nothing at its joints (186.7 kN/m with f22 at 0, 0.005 with f11 at 0: RX7L of ETABS 23.2, 2027-01-01). It is most likely what rounding leaves in ETABS where nothing resists it, so it is not copied; of the second no two ways of working give the same number. Modifiers of 0 on beams, and walls and slabs with released edges, free or on springs, are ETABS's own in every kind of load case (RX7L, RX7N: 400,000 values) | Nothing to check: they are the program's own |
| A time history that a load pattern drives, in ETABS, where a loaded frame that changes along its length stands on a support | ETABS gives each end of such a frame half of its whole mass, whatever its segments and ends (RX7N's Assembled Joint Masses, ETABS 23.2, 2027-01-01: 11 frames), and what a pattern puts on the supports is the same as in a static case, where these frames are ETABS's own (RX7L, RX7N). Made here since then | The history TH1 of our script GBB (pc-captures/gaps-053) |
| The joint masses of a frame that changes along its length, in ETABS: read from ETABS's own table | Nothing of ours uses them in ETABS. It gives both ends the same (RX7N, 23.2, 2027-01-01: 12 such frames and 4 beams between columns), where SAP2000 gives the heavier end more. Its forces, and what its loads put on a support in a time history, are ETABS's own numbers | Nothing to check |
| An angle turned on its legs, and any section whose axes are coupled, in SAFE: its members are read from SAFE itself | ETABS's own numbers are the same as ours (RX7L and RX7N of ETABS 23.2, 2027-01-01: leaning, turned, with end offsets, modifiers, insertion points and releases; linear, P-delta, nonlinear, spectrum, history cases and modes), SAP2000's too (RS17) | A SAFE model with one angle as a beam |
| SAP2000's reactions of a time history with a load pattern, where a member at a support is one that is not worked out | What the load puts straight on the support is not known, so they come from SAP2000 itself. In the others it is added since 2027-01-01: they were too small by it (RS17) | Nothing to check: they are SAP2000's own |
| A response spectrum where links with effective damping or a material with modal damping add to each mode's | Made here since 2027-01-01: what each adds to each mode is in the run's files, and the base reactions of five spectra are ETABS 23.2's own in two models (RX3 with dampers, RX4 with a material's 0.03 too), SAP2000 26.3's with dampers (RS2N). A material's in SAP2000 was not compared, and an ETABS function made for another damping than its case's is left to ETABS | A SAP2000 model with a material's modal damping, and an ETABS spectrum case of another damping than its function's |
| A copy with a finished analysis opened a second time when ETABS ends while opening it (2026-12-31) | ETABS ended once so, and the analysis of 35 minutes was removed with the copy | It happening again: the run window says "tried once more" |
| SAP2000 that answers no table any more is said at the end of the Run (2026-12-31) | Three Runs in a SAP2000 window that had failed a text import: every table was listed as empty, and the Run said that everything came back | The same line shown by such a Run |
| A shell result of a mode after the first few (8 of 30 on the large model), given when it is picked | The same rows as in the whole, on m5 and s5 | A look at one of them after a Run |
| A minimised ETABS window kept up while a file opens | A file opened in a minimised ETABS gave error miOpen and half a model | A Run started with the window minimised |

## Spectra and time functions by code (ETABS)

ETABS 23.2's own saves FN1 to FN4 (2026-12-23) hold 471 functions of every table it has, and the Engine writes each of them the same
byte for byte (`EdbFunctionCodesTests`). What they do not show:

| What | Written from | What would prove it |
| --- | --- | --- |

ETABS's saves of 2026-12-31 (NPZ11, U1 to U7, 62 functions, and its form's TSC-2018, F09) added a site by latitude and longitude, zip code or island, a site class F with its
coefficients, Eurocode 8 for every ground of Norway and Portugal, for Malaysia's three territories and for Other, the Italian 3274's elastic levels, the zone User of
KDS 41 17 00 and SNiP's soils IA and IB. The Engine reads each with ETABS's values, writes it the same and words it in the .e2k as ETABS does. A file with a zip code or an island did
not open in the Engine before. ETABS looks Ss and S1 (ag, F0 and Tc*) of a place up in data of its own, which the Engine has not: the form asks for them. ETABS's own .e2k export stops
at a Eurocode function of Other or an Italian one with ag, F0 and Tc* given that its table made, not at its form's (FORMS7): the Engine fills in what the form does. Choices ETABS does not have are out of its forms: the 3274's SLD, Mexico CFE-2008's I 0.9 and 0.7, Peru 2014's A1 and
A2, Venezuela's 0.65 and 0.85, TSC-2018's ZF. ETABS's own table names the zone of a KDS function one line too far down (I as II, II as User): its file is right.

ETABS's saves NPZ14 and its forms' FORMS6 of 2026-12-31 added the rest: R, D and I of TSC-2018 and its vertical spectrum, Malaysia's grounds C and E (its form's functions export,
its table's do not: the table leaves the soil depth out, which the Engine fills in; with its tick for a deposit of more than 30 m, every ground: FORMS7 and NPZ15), SNiP's soil IA and its vertical spectrum, and the .e2k's own words of KBC 2009, Mexico CFE-93 and NTC-2004,
NBCC 95 to 2025, NEHRP 97 and NZS 1170. The curves of these are in `tests/fixtures/etabs-spectrum-points.txt`. SNiP's vertical spectrum is as ETABS works it: 2.25 agv/q with agv 0.8 or 0.9, whatever
ag is. ETABS has no vertical spectrum of ASCE 7-22, so the form offers none. ETABS's .e2k has no direction for TSC-2018 and reads a vertical one back as horizontal: the Engine's has its points.

A site class F without its own coefficients stays User Defined points of the same curve, and the save says so: the program has no values for it either.

ETABS also opened the 48 functions the Engine wrote at places no save had shown (EF2.EDB, 2026-12-24): it read every choice as it was written.
ETABS opened 395 functions the Engine wrote (EF1.EDB, 2026-12-23) with the values given and the Engine's curve, but for these, which stay
User Defined points now because ETABS's own curve is another: Peru E.030's irregular structure (ETABS takes a quarter off R again at each
opening: 7 became 5.25, and its save held 3.94), NBCC 2015 (its save puts Sa(5.0) where F(5.0) is, so 5 s is wrong when the file is opened
again) and SP 14 at seismicity 9 with soil
III or IV (it gives nought, and the form gives no spectrum). The first two are ETABS's own saves of functions made by its own tables too.

ETABS left 18 of these tables out of the .e2k it wrote of FN2 (NBCC, the Italian codes, KBC, KDS, Mexico, NEHRP 97, NZS 1170); NPZ11's have its words for the Italian 3274, KDS and
Mexico CFE-2008, which the Engine now writes too. One of those made in the
Engine goes into an exported .e2k as User Defined points. One read from an .EDB has no points there, and an .e2k does not carry it, as with ETABS's own export.

## The right-click Information forms (2026-12-26)

ETABS's and SAP2000's Information forms are built from pictures of each (ETABS Ultimate 23.2 and SAP2000 26.3, 2026-12-26 to 2026-12-31). SAP2000's, with values given to a frame, an area,
a joint, a cable, a link and two solids, locked and not, have the rows, words and four decimals of its pictures of 2026-12-31. What no picture or save shows:

| What | Written from | What would prove it |
| --- | --- | --- |
| A beam's named end releases ("T; M22; M33", as pictured on COMP1): the words of the other three, P, V2 and V3 | The same way | A picture of a beam with each released |
| SAFE's Information forms: the order and words of their rows | ETABS 23.2's help pages of the same forms, and the look of ETABS's | A picture of each form's tabs |
| An opening's Design tab: not made; a wall's Wall Curve Type is shown, not changed | | A picture of the tab |
| A frame's Design Overwrites and the overwrites forms: End I and End J of an automatic end offset (blank here), a composite beam's deck and floor sizes (blank), "Program Determined" of the pier and spandrel items that no picture shows (ACI 318-19's pier is pictured at six thicknesses and in US units), whose program's own value is not read from the .EDB | The items' own words | Pictures of each on a designed model, with its .EDB |
| A composite beam's Consider Axial Force and Magnify Moments, Lx, Ly and Lz: shown, not changed, as ETABS's table has no column for them | | A save with each changed |
| A composite beam's Vibration tab: its values under a code other than AISC 360 and IS 11384, and IS 11384's under Running and Rhythmic | Shown as Program Determined; the rows are AISC's | A picture of each |
| A support line on layer Other (A and B are ETABS's own records, 2026-12-31) | The number 0, as ETABS's design strip and slab rebar on Other have it | A save with a support line on Other |
| A strain gauge, slab panel, support line or slab rebar given another unique name: made again under it, with a GUID of its own | | |
| A link given another unique name (the record's name alone changes) | | ETABS opens such a file (CLICKS2 line 7 has ETABS's own) |
| Slab Information: the rows of Joint Offsets and Edge Releases of a slab that has some, and the words of a value other than the default | The items of the Assign forms. The form itself, its rows with everything at its default, and its Loads are as ETABS 23.2 pictures them (P3, 2027-01-01) | A picture of a slab with offsets, a released edge and a thickness of its own |
| The "..." button that opens an item's own Assign form | The program's property lists elsewhere | A picture of such a row picked |

## Forms pressed one by one (2026-12-30)

Every form of the three programs was opened, filled and saved on real models. These are written where nothing showed the place, or a
value no save holds:

| What | Written from | What would prove it |
| --- | --- | --- |
| Frame Self Weight Option (Full Length, Clear Length) of End Length Offsets, SAFE (proven in ETABS 2026-12-31) | The four bytes after the rigid zone factor, 0 in every file we have, all of them Auto | A save with one frame of each |
| The Dining and Rhythmic thresholds of a walking vibration: ETABS greys both, so nothing to prove (named releases new, changed and deleted, a walking vibration new, changed and deleted are proven, 2026-12-31) | The number between the ones saved | Nothing asked |
| SAFE (proven in ETABS 2026-12-31, but for the notes and colour): a line or area spring's nonlinear options, colour and notes | A point spring's | A save with each |
| SAFE: bar sizes of quick cracking, least compression ratio | ETABS 23.2's file with 16 and 20 | A SAFE save with other sizes |
| SAFE: grid systems, reference points, uniform load sets, dimension lines, the order of load cases | ETABS's records | One of each |
| SAP2000's Virtual Work Diagram: the numbers of areas (an area with stiffness modifiers, layers or a membrane or plate section gets none; SAP2000 writes no number on an area, only its colour, and on RS2U every area is in the lowest band, as here; a thickness overwrite is not counted); frames warmed or strained by a load, whose axial part SAP2000 may take without the load's own; released ends; the decimals in units other than kN, m (4) and N, mm (2) | Frames are SAP2000's own on RS2U, SDL and EX, in both units (2027-01-01): the work of the forces the joints' movements give, a load's own bending between the joints left out, each mesh piece by itself, over area times length | The same picture with a warmed frame and a beam released at one end, and an area with a colour above the lowest |
| SAP2000's Hinge Results beside a hinge with numbers: how far the borders reach, and the backbone | The form, its two menus, the list's order and the axes of a hinge without force or turn are as in seven pictures of RS2U (26.3, 2027-01-02). All its hinges stood at 0 there, and SAP2000 drew no backbone with the box ticked; ours draws the one of its tables | A picture of the form with a hinge past yield |
| SAP2000's joint marks outside plan: a joint held in U3 alone (two crossed circles), one held in two directions or in some turnings (the star, or a post and two lines), and how their size follows the zoom | Fixed, pinned, held in U2 alone, held in R1 alone, joint springs of all six directions, and the joints under a slab and a beam on springs look as on SAP2000's close-up pictures of RS2U and DM (26.3, 2027-01-02) | A picture of joints held one direction at a time |

Not in the program's own file:

| What | Where it goes |
| --- | --- |
| A custom joist whose top chord is two channels and whose bottom chord is two angles: its two plastic moduli and the height of its plastic axis | ETABS's own redrawn record of one such joist (NPZ16's E-JCL, 2026-12-31) says 0 for the three, of another (NPZ15's E-CJ2) the true ones; the Engine writes the true ones for both. No analysis uses them. All else of the seven chord pairs is ETABS's: areas, inertias and elastic moduli the same, torsion within 1.2%, shear areas within 1% | What makes ETABS stop at 0 |

## SAFE's forms beside its pictures (2026-12-30)

Every SAFE menu and form was laid beside Ehab's pictures of SAFE 20.1. These were added, or changed, with no picture or save that
shows them:

| What | Written from | What would prove it |
| --- | --- | --- |
| The words of SAFE's File menu, Edit > Add/Edit Tendons, Assign > Tendon and Tendon Loads, and the submenus of Design > Concrete Slab Design | The forms' own titles and ETABS's menus | A picture of each menu open |
| A strip's user covers, and a slab's finite element based overwrites (covers, reduction factor, ignore PT) | ETABS's records and table fields | A save with one of each |
| A tendon section's notes, colour and new name | The other sections' records | A save with one changed |
| A slab's rib location in the .FDB (in the file itself since 2027-01-02, gap 55) | The two numbers where ETABS 23.2 keeps them (its saves R1 to R5): SAFE's area record has the same 57 bytes there, all 0 in every file seen | A ribbed slab with a rib location of 1.25 and 2.5, in SAFE 22.7 and 20.1, saved |
| A floor cracking analysis written into SAFE 22.7's .FDB (since 2027-01-02, gap 55) | Two of SAFE 22.7's own rafts have short and long term cases in the same record, with the form's defaults: SAFE 20.1's order with one more whole number after the kind, which is left as it is | One long term case with every value changed, saved |
| A hyperstatic case on Statically Determinant Restraints, and its user points | The Springs case; the points are beside the .FDB | A save with each Restraint Type |
| A concrete L or tee, a channel, a Ritz case drawn new | ETABS's records | A save with one of each |
| "Increase Flexural Rebar For Enhanced Concrete Shear Capacity?" is Yes in a new model | The picture of ACI 318-19 | A new model's preferences |
| Modify/Show Options of the result tables in Choose Tables | Not built: the button says so | A picture of the form |

## Many definitions renamed or deleted at once (2026-12-30)

Engine Commands > Rename Many and Delete Unused Sections and Materials (Ahmed: "add them yes"). Saved and read back on real models of the three
programs with nothing lost; no program has opened one of these files yet. One definition at a time is proven in ETABS 23.2 (RN1 to RN5) and SAP2000 (NP5).

| What | What the Engine goes by | What would prove it |
| --- | --- | --- |
| SAFE 20.1 and 22.7: many names in one save | One renamed, as above | One save, opened and run |
| SAFE: over a hundred unused sections and materials deleted in one save | ETABS and SAP2000 did this on 2026-12-31: opened and run, the results the program's own. In SAP2000 the frames' design sections had kept their old places and the frames were analysed wrong, corrected the same day | One save, opened and run |

## ETABS's design forms beside the pictures of 2026-12-31

ETABS's gauges, walls, punching, pier sections, results, preferences and detailing forms were laid beside Ahmed's pictures of ETABS 23.2. What
follows is in no picture, save or table:

| What | Written from | What would prove it |
| --- | --- | --- |
| The scale of a strip's diagram in a model of another size; the length of the blue lines where bars are wanted | Both diagrams are pictured on the plan and in 3-D (2026-12-31); the scale is measured on them | A picture of a second model |
| Slab reinforcing on the finite elements and crack widths, in ETABS and SAFE (2027-01-01) | The values are in no table of either and not in the saved model, so the window shows the title, the colour bar without numbers and "No values". From knowledge, never seen (ETABS Plus has no slab design): the two titles, "Slab Finite Element Design - Direction 1 - Top Reinforcement Intensity (Enveloping Flexural)" and "Crack Width - Slab Bottom Face (case)" | The forms' pictures and the title of the strips' view | A picture of each view from ETABS Ultimate or SAFE, and a table or an API call that gives the values |
| Contour averaging By Selected Groups for a shell in none of the groups picked, which keeps each element's own values here; how ETABS rounds the ends of the contour range | The pictured form, and M11 with None (2026-12-31), which is drawn element by element as ETABS's | A picture with one group of two picked |
| The diagram form of a frame (right click on a drawn force diagram), laid out as ETABS's and SAP2000's pictures of 2027-01-01, its values equal on one beam of each: ETABS's "Relative to Frame Minimum" where a beam moves both ways, and turned or sloped beams (the box says why it is empty); inside an element with a rigid end zone the line is ours, its values at the mesh joints ETABS's; which of equal loads the "at" names (the first, as on two of its three pictured members); ETABS's minor deflection is seen with the story's minimum taken off only. SAP2000's Max Env and Min Env alone, what an envelope reads under Scroll for Values, "Relative to Beam Minimum" where the member moves both ways (the box says so), and the minor deflection of a column | FORMS336: ETABS's beam in Dead, a sum and an envelope; SAP2000's in DEAD; its beam and column in an envelope and its column's deflection, all three ways, equal to its pictures (views-last 8a to 8g, 2027-01-01); ETABS's beam that a load lifts, with rigid ends, all four ways (7a to 7d); its brace shows no deflection, as ours | A picture of each |
| SAP2000's stress items in that form: the number of each stress point is its place in SAP2000's table (Point 0 the centroid, as pictured) | The pictured items; the table's rows | The same beam's table |
| SAP2000's Joint Displacements form of a case with steps: a list of them above the numbers | The same form for DEAD and for an envelope is SAP2000's own (pictured, 2027-01-01) | A picture with a history |
| Tendon Calculated Loads after a run (2027-01-01): the values of the program's own table of the tendons' forces, each at its station along the tendon; without such a table the form says so and nothing is drawn | From knowledge: the table's name (Tendon Forces, Tendon Calculated Loads or Element Forces - Tendons) and that the values stand along the tendon. Tendons need ETABS Ultimate. Material Usage is in none of ETABS 23.2's menus, so it stays in Engine Commands (Ctrl+Alt+E) | A run model with tendons, its tables and the picture |
| ETABS's Time Dependent Properties for Concrete: the largest value of all four curves of all eight codes is ETABS 23.2's own for 4000Psi with the form's first values (ACI 209R-92 moist cured and loaded at 7 days). Also ETABS's own (gap 85, 2027-01-02): CEB-FIP 90, ACI 209R-92 and Eurocode 2-2004 at 40 and 80% humidity, ACI 209R-92 steam cured and loaded at 28 days, Eurocode 2-2004 with cement Class N and S, and the lightweight grades of Eurocode 2-2004 (ETABS raises the whole shrinkage, EN 1992-1-1 11.3.3 the drying part only) and LC20 to LC80 of Model Code 2010. Not seen: ACI 209R-92 loaded before 7 days, other ages at loading, the other codes at another humidity, cement or environment, which go by the code's own formulas, and Model Code 2010's lowest grades. NZS 3101-2006's creep and shrinkage are drawn from 40 to 80% humidity (ETABS's own at 40, 50, 60, 70 and 80%, a straight line between). | ETABS 23.2's forms and the largest value it prints under each plot (LAYOUT/F, 2027-01-01) | The largest value under each plot |
| The same in SAFE's `.FDB`: taken as ETABS's, whose record it is (Ahmed 2027-01-01: assume SAFE and check later) | ETABS's TD1 | One SAFE save with a GL2000 concrete and one with user curves |
| Curved beams, walls and slab edges in SAFE (2027-01-02): drawn and changed as in ETABS, kept in the `.FDB`'s own curve record; a `.f2k` has them straight and says so | ETABS 23.2's saves of each curve (F1, G05, G06, W17 to W19); the record is the same class and format in SAFE 20.1 | One SAFE save with a circular beam and a curved slab edge |
| Frame Property Export to XML File: the file has the form of ETABS's own property libraries and our import reads it back; ETABS itself has not opened one. A section of a library ETABS has already is refused, as are shapes in none of the libraries | ETABS 23.2's library files and its form | Import New Properties of a file the Engine wrote |
| Merge Shells of ETABS: floors of more than one story or section merge each among themselves, and what Hide Common Edges hides in the preview | ETABS 23.2's form and its preview of one merged area | The form with floors of two stories and two sections |
| The confined stress-strain curve of a tied column where no peak was read: the larger pressure of its ties over 0.10 of f'c with the smaller under 0.04, or over 0.22 with the two unlike. It goes by Mander's own strength surface there; over 0.30, ETABS's value at 0.28 (2027-01-02) | Everywhere else ETABS's own table was worked out from 40 peaks (4000Psi), each given to the last digit shown, its fall between 0.20 and 0.26 with both sides held alike too | The peaks of ETABS's Mander Confined plot for two columns with many more ties one way than the other |
| Design components of the concrete shells other than As, Asw, the spacing and Crack Phi: N11, N22, N12, NDes, Nc, fc and Layer Thickness in ETABS (2027-01-01) | The fields and the titles SAP2000 26.3 has for the same design; a component that is not in ETABS's table shows its title and no values | A picture of each, and ETABS's Concrete Shell Summary with every column |
| Drawing Sheet Setup: whether a Metric (ISO) sheet's sizes are in inches in the file | Every type, size and value is as pictured (2026-12-31, A0 again on 2027-01-01, A4 and the first form on 2027-01-02); the Engine keeps inches, as for the other types | A file saved with A4 |
| SAP2000's design sheets (right click on a designed frame): values SAP2000 gives in none of its tables stand as a dash (Ahmed 2027-01-01: a dash, never a value of ours). Steel: L, KL/r and L/r with their limits, the lambdas and the axial compactness, Ae, Se33, Se22, phi*Mn "No LTB" and "Cb=1". Concrete: design Pu, M2 and M3, the minimum moments, Cm, Delta, K, Vu, phi*Vc, phi*Vs, Vp, dc, VuTop, VuTot, the joint's phi*Vc and area, a beam's design moments, torsion and capacities, and the 6/5 beam/column ratios where the table's columns are empty. The framing type of a frame left to the program is known for seismic category D only (Sway Special), a dash for the others | Every other value is SAP2000's own on DM (26.3, 2027-01-01) | The values: nothing, no table has them. The framing type: one sheet each in categories B and C |
| SAP2000's File > Import > AutoCAD .dxf File: proven on D7.dxf with every layer ticked (2027-01-01) but for two places where the Engine brings more: SAP2000 leaves out the last side of an open polyline, and a 3D face taken as frames gets its diagonal in place of two of its sides. Here every side drawn is a frame | Nothing drawn is lost; a frame's I end is its lower, left or nearer end as there | The engineer's choice |
| The CSI Calculator: the words and examples of all but the first function of each type's list (Basic Math apart), and that the formula is in the unit of its list while the result is in the box's. In ETABS's Information forms: what stands under the closed Rebar Ratio row, and from which size on the polar inertia is written in powers of ten (we take 1E12; 2.16E10 is in full, 6.104E12 is not) | Its key (Shift+Enter in a number cell of the design grids), menus, groups, and all seven function lists with the first function's words are as ETABS 23.2 pictures them (P4 and 104, 2027-01-01) | One result with another unit picked; the Rebar Ratio row opened |
| SAP2000's Shell Layer Stresses and Strains (2027-01-01) | The form, the title and the top of a layer are SAP2000's (a40-*, RS27: S11 of L3, A, Top from -17.319 to 7.699). So is the list of places of a layer with two points. Assumed: that list for other numbers of points (one in the middle is called Mid), the title by the layer's name only (without the section), principal values between the points from the three components, and an envelope's there on the straight line | A layer with three points, and SMax of an envelope at the top |
| ETABS's automatic scale of the deformed shape and of the frame diagrams (2027-01-01) | The largest value is drawn at 7.5% of the window's height in the model's units as ETABS first fits it, never over 0.75 of a story, and the scale is cut to one figure. Measured on six models of 4 to 20 stories and RS1P; ETABS's own rule is stated nowhere. The values are not touched by it | The sizes measured on ETABS's pictures (displays-0102) | A picture of a building of another shape, with its scale factor in the form |
| The design window of a right click in ETABS and SAFE (2027-01-01): a concrete beam, a design strip and a punching check | Laid out as ETABS's Concrete Column Design Information (c7-concrete-column), SAFE as ETABS. The list has the governing combination of the tables, where ETABS lists them all; Details shows the table's values of the line, as ETABS's sheets are in no table | A picture of each in ETABS and SAFE |
| Display Punching Check in ETABS and SAFE (2027-01-01): "Punching Shear D/C Ratios/Shear Reinforcement", the ratio with the rails x studs under it | The fields of ETABS's table "Concrete Slab Design - Punching Shear Data" (Ratio, NumRails, StudPerRail, and Status in words where nothing was worked out); where and how ETABS writes them is assumed | A picture from ETABS Ultimate, or SAFE: ETABS Plus has no slab design |
| Hinge dots of both programs, B C D E or IO LS CP, with their bar | The program's own hinge table; the bar as pictured without a state | Hinge states from a licence that gives them: this one gives none |

## The results windows of 2026-12-31 (pushover, spectra of joints, hinges, energy, ratios on the model)

Proven on a test model made for it (RS1P, ETABS 23.2.0), against ETABS's own pictures and tables of 2026-12-31, before and past the first yield: the target
points and every calculated value of ASCE 41-13 NSP, EC 8 2004 and NTC 2008 (within 0.1%), the performance point of FEMA 440 EL, elastic (0.03%) and past yield (0.02%, its damping
0.2%), Response Spectrum Curves at 6 dampings (the last digit but one), Combined Story Response, the soil pressures and the diaphragm forces. Not proven yet:

| What | Why |
| --- | --- |
| The point of FEMA 440 EL from the tables alone (no result files beside the model), elastic or within three steps of the first yield | It depends on digits that ETABS's tables round away, so the window says so and shows no point. From the run's own files it is ETABS's (RS1P: within 0.03%) |
| SAP2000's pushover points: ATC-40, FEMA 356, FEMA 440 EL, ASCE 41-13 NSP | The curve is SAP2000's own (RS2U, 26.3). Its points come from its own tables for a Pushover Named Set. Without one they are worked out from the run's files as SAP2000 does, equal to its tables in every printed digit on four frames, one of them bending at a brace's compression limit (RS2W to RS2Z, 2026-12-31): 5 to 10% damping (FEMA 356: 5% and 10%), site classes C and D, behaviour types A, B and C. Since 2027-01-01 also on curves that lose strength by heavy P-delta, one from gravity that moved the frame back, and with dampings past ATC-40's limits (RS28, 80 sets, every digit; where SAP2000 finds no target the window says so). Not proven, so still asked for as a named set: a coefficient target where the curve is still perfectly straight (SAP2000's own answer there hangs on rounding). A demand past the curve's end is as SAP2000 has it since 2027-01-01: its last step is named as the target, with the factors of its table (ASCE 41-13, RS2Z), or no point is found (ATC-40, FEMA 440 EL); the window says so. Its options are all equal to SAP2000's (REF6S, REF6T, RS28); your own C3 in FEMA 356 counts there only beside an own C2, and then in C2's place (pictures of 2027-01-02), and the window says so. The window is laid out from its pictures; the family of demand spectra and the constant period lines lie on its pictures of RS2Z (the family's points past 3 s are read to the picture's width of a line). Axis data and Update Plot without closing the parameters' form are not in it |
| ETABS's Plot Functions: its two lists, the forms of each kind, the forces of a pier and Location Type (Relative, Absolute Distance) are its own (gaps-053/pictures 106-*, 2027-01-01). Acceptance Criteria D/C Ratios are in the list and say that no table has them at every step. A beam's value is the one at the nearest station, and where two elements meet the one of the element that begins there, as ETABS's is (B1 of RS1P at 0.1 and 0.13, 2027-01-02); a column's and a brace's the same way, not pictured. A pier's bottom is at 0 and its top at 1, as ETABS's; a place between says that the table has none. Of a wall, only Selected Joint, Local and no offsets are offered, with one row more than ETABS has, the shell element of the joint. Input Load draws the case's function by its scale factor, time factor and arrival time at each output time (after its last point the last value is kept), the names of its rows are ours; the response types of velocities and accelerations | The program lists no table of the ratios at every step. Base FX, a joint's displacement, the link loops, the spectrum table, the energy parts and the plots' axes are equal to its pictures (RS1N) | The plot of a pier's moment at a relative distance of 0.5 |
| Divide Frames on a spline or Bezier beam in an ETABS model (since 2027-01-01): cut and drawn as ETABS does it, also where its two halves meet 140 mm past the middle of 4.3 m and the second starts by going back | Five saves of ETABS 23.2 (DIV1, CUR-T5, CUR-3, CUR-BEZ, CUR-UNEVEN; tension 0 and 0.5, two and three parts, a Bezier curve): every point of four, and the cut of the fifth within 0.2 mm, two points of its curve half a step further along. Those are in mm. In kip and ft ETABS draws in feet, not in mm: both beams of CURFT (2027-01-02) equal within 0.00001 ft. A model in metres or inches is taken as the one in feet: a curve under 1,024 units is drawn by the finer steps | One curved beam divided in a model kept in metres |
| SAP2000's automatic size of a diagram and of a deformed shape: 4.5% and 5.1% of the window's height for the largest value the window shows | Measured on three pictures (RS2U in its plane and in 3-D, DM), 30 to 34 dots of 708; whether it follows a later zoom was not seen. The names of Z grid lines are not shown in a plane view |
| SAP2000's Response Spectrum Curves, Plot Functions and Hinge Results: laid out from its pictures (RS2U, RS2N, RS4, 26.3), their numbers checked only on ETABS's results in SAP2000's table form. A user's own modes are not offered here; the named sets' form for plot functions is laid out as the spectrum's, its own words were not seen, and the sets are kept by CSI ProMax, not in the model; Load Functions draw the case's function by its scale factor at each output time and a place inside a shell is taken between the joints of its element, both equal to SAP2000's plots (RS4, 2027-01-01); a function that ends before the case keeps its last value, which was not seen; a frame's function is equal to SAP2000's (RS2U, LMH, 2027-01-02); the colours after the first; the backbone of a hinge that yields | SAP2000 Plus ignores frame hinges, so every pictured hinge value is 0; its tables of these models hold no history at every step |
| ETABS's Hinge Response: no backbone for an interacting hinge (ETABS shows none), and none for a hinge whose scale factor is its yield value; the largest and smallest plastic deformation count up to the step shown | Two pictures of a moment hinge and of a column hinge (RS1P); they show the first step only |

## Views, snaps and named views (2026-12-31)

Built from ETABS 23.2's, SAP2000 26.3's and SAFE's forms, menus and saved files. No picture shows these at work:

| What | Written from | What would prove it |
| --- | --- | --- |
| Snap Options > Intelligent Snaps (line up with joints and grid points), User Mesh Joints, and what Drawing Scale does: ETABS zooms nothing with it, nor does the Engine now | The names on the form. Parallels takes the direction of a frame, edge or grid line from the last point, as pictured; Intelligent Snaps do not take the last point's level (views-last 6a to 6c, 2027-01-01) | A picture of a pointer level with a joint, with Intelligent Snaps on |
| N taking the next snap | Asked for by Ahmed | Nothing in ETABS: the key is the Engine's |
| ETABS's Connections (Set View Options): the base plate of a column that is not a steel I (its ring and ratio show, not its plate), and a design still held in an unlocked file, which ETABS shows and the Engine only once its results are read | A designed end and a column's base plate are as ETABS 23.2 draws them: a level ring in the colour of the D/C ratio with the ratio beside it, and under an extruded column the plate with its bolts, at the sizes ETABS keeps in the model file (48 connections; views-last 10a to 10e; AISC 360-22 example 005; 2027-01-01). An end that only has a Moment Frame Beam Connection Type has no mark (views-last 2a) | A base plate under a tube or pipe column |
| Set Display Options: ETABS's words for a nonprismatic member with parameters of its own (without, "Default" above its middle), a column's rebar ratio in 3-D and edge releases other than bending, and which box writes "N.A." on every beam; the ribs' start, the footings' and soil layers' look. ETABS writes the texts of one member over each other, the Engine under each other | Its words for modifiers, partial fixity, T/C limits, materials, cardinal points, line and area springs, mass, mesh options and edge constraints, and the dots of releases, are from its own plan (LABELS, 2027-01-01); end length offsets, output stations, hinges, splices, thickness overwrites and a released bending from views-last 1a to 1h (2027-01-01) | A picture of each of the others alone |
| SAP2000's extruded frames: which way a column's channel or angle faces; the fillets of a channel, a tee and an angle (drawn as an I section's), and none on two channels or angles; the edges' colour in a view by sections or materials (Frame Edges, as in the view by objects); how Options > Colors > Darkness darkens the faces at other values than 0.5 (taken as even); SAP2000's Show Guide Structure changes nothing in the picture, as in SAP2000 26.3 on a frame model with and without limits | An I section, a channel, a tee, an angle, a double angle, a pipe and a tube were pictured (views-1231, 2026-12-31), a double channel and a filleted I with and without their thickness too (EXTR.sdb, 2027-01-02). The edges' colour is the model's Frame Edges, black in one pictured file and blue in the other, as each file holds it | An extruded view by sections of a filleted channel; a connection in ETABS's 3-D view |
| ETABS's automatic size of a diagram and of the deformed shape, in a building whose stories are not equal: the story it goes by is taken as the height most stories have and a quarter of what the highest has more | TOWER alone has unequal stories (5 m, then 3 m): all its numbers are equal to ETABS's in a wide and in a narrow window (narrow-window-sizes.md, 2027-01-02) | The factor ETABS shows for another building with unequal stories |
| Joint and member results read from ETABS's files while it still saves its model (gap 77) | Seven large Runs wrote their files in one order; the files are copied only after the last is closed by ETABS and nothing changed for 5 s, in a way that gives way to ETABS at once | One large Run whose .EDB is saved whole |
| ETABS's diagrams with Show Contours are drawn at three quarters of the size without | One model in one window (RS1P, moments of Dead: 0.08 and 0.06; b1-values, b1-contours, 2027-01-01) | The factor ETABS shows with the contours on, for another model |
| The step of SAP2000's contour scale between 3 and 4.5 (taken as 3, 3.5, 4 and 4.5) | 4.5 itself was seen, where 4.2 to 4.4 would have fitted, and every step seen from 5 on goes by a half | A scale of SAP2000 with a step of 3 to 4 |
| Soil Profile for Areas draws nothing: an area spring of ETABS has no soil profile (its table: user specified or link properties) | The table's columns | One picture with the box ticked |
| Shading within Element in SAP2000 and SAFE (the light falls on each element as on a slightly rounded one; ETABS draws flat slabs as without it, views-last 5, 2027-01-01); Printer Line Thickness counted in dots of a 600 per inch printer | The manual: "a shading effect is added to the fill"; "minimum thickness of lines output to the printer, in pixels" | A picture with the box on; a print of ETABS beside ours |

## Slabs laid out along lines, and tendon profiles (2026-12-31)

| What | Built from | What a save would show |
| --- | --- | --- |
| Tendon Vertical Profile: the eleven span types, their drawing, the layer and the minimum radius are ETABS 23.2's own (LAYOUT, 2026-12-31). Not proven: that Current Vertical is the drawing's vertical to horizontal scale and the three buttons beside Pan change it, the four buttons after Delete Support, and the minimum radius of a tendon drawn in a U.S. model (36 in, from ETABS 23's edited text) | The form's pictures | The form's button tips, and one tendon drawn in a model in kip and ft |
| Design strips, support lines, slab panels and quick tendon layouts are ETABS 23.2's own, in the model and in the .EDB (its 13 saves of LAYOUT on grids of 6, 6, 8, 9 and 9 m, 2026-12-31: every line the same). Two things differ on purpose: each support line has a number of its own, where ETABS starts from 1 again at each call, and a panel made from support lines may start at another corner. Not proven: Auto Widen Entire Strip of Edit Strip Widths (half way to the strips beside it here), a grid crossing with no joint on it, and the same layouts in a model in inches or feet (1, 1.5 and 2 in for ETABS's 25, 40 and 50 mm, 8 in for its 200 mm) | The 13 saves | One strip with Auto Widen applied, saved, and one Quick Tendon Layout in a model in kip and ft |
| Reset Supports and Spans to Default: Reverse Parabolas between the column strips that cross the tendon, by the slab's thickness, as ETABS's B1-distributed-then-reset. ETABS 23.2 gave the first span of every one of its 68 tendons the depth of an 18 in beam (457.2 mm), also where the slab is 200 mm thick or the beam 600 mm: taken for a fault of its own and not copied | The save | The same reset in a flat slab with no beams |
| In SAFE, tendons along strips, support lines and beams: the form's fields, the tendons' number and spacing | SAFE's Quick Tendon Layout as its help has it | SAFE's own form and one save after it |
| Assign Pier and Spandrel Force Acceptance Criteria: how the two forms are laid out, and what they show with walls of several piers selected. The values, the .EDB and the .e2k are proven (ETABS 23.2's saves A02 to A12) | The fields and words of ETABS's own two tables | A picture of each form, with the type at Force and at the ratio |


## SAP2000's Extrude, built before its proof (2027-01-01)

ETABS has neither form: its Extrude is linear or radial only. Ahmed 2027-01-01: write them from what we know, and prove them once his PC is unlocked.

| What | Built from | What would prove it |
| --- | --- | --- |
| SAP2000's Interaction Surface of a concrete column in a model file not in kN and m, and the window's MM, PM3 and PM2 angles | The surfaces SAP2000 26.3 saved with a small model in kN and m; the numbers are taken in the file's own units, as its others are | A small model saved after its concrete design in kip and inch, and its Interaction window beside ours |

## Load tools in SAP2000 and SAFE (2026-12-31)

Proven in SAP2000 26.3: one file with every load tool used once opened with no message and its export has every value as written
(frames without a section, beams between levels, trim, extend, copy, a tendon, site criteria, assigned and pasted loads, a record);
SAP2000's own .dxf import gives the same objects at the same places. Its two saves with a time history matched to a spectrum open and
read as their forms showed them.

- A time history matched in the Engine is written into a .SDB as a matched one. SAP2000 26.3 opened two (L418-E), showed their choices and
  saved them unchanged, with no message. The spectra on its form are SAP2000's own drawing: they stay empty until an input is changed and Match
  Time History is pressed there. One with a frequency range of its own
  (MATCH1, 0.5 to 10 cyc/s, 2027-01-02) reads with its range and all 1,501 points. SAP2000 leaves a matched function out of the .$2k it writes, so in our .s2k
  it is a user time history with the same points, and the file's notes say so. Matched in the Engine with both boxes
  on Program Default, in the frequency domain, the points are SAP2000's within 0.0001 g at all 1,501 (M1 and MATCH1, the largest 0.65 g). Not compared: the same rule
  with a target or a record of the engineer's own, matching in the time domain (the Engine's own way), and ETABS's form, which has the same defaults here. Ss 2.2811 and S1 0.9453 of SAP2000's
  default target are worked out from its points; its note names only the code, the zip code and the site class.
- SAFE: the same tools were used on two of SAFE's own files, saved and read back right by our reader. Not opened in SAFE.

## A new model's .EDB and .SDB

Since 2027-01-01 the Engine ships with ETABS 23.2's and SAP2000 26.3's own saves of a small model, and a new model is written into a copy of one. Every New Model
template was saved and read back the same by our reader. ETABS 23.2 opened two of them on 2027-01-01, saved them the same and analysed one; SAP2000 26.3 opened three, saved them the same but for the design procedure of concrete areas (put right since) and analysed two. Its Define forms showed good values and no message, and a new file with the correction was saved by SAP2000 with nothing different. A new ETABS or SAFE model with no story is saved
with one, as the program keeps no model without.

## CSI ProMax in the Tools menu, a recent model that is gone

Seen in ETABS 23.2 on 2027-01-01: it stops reading ETABS.ini at a recent model that is no longer on the disk, and leaves out the plug-ins. Such a model is taken out of
the list. Seen for the fifth recent model. Not seen: another place in the list, SAFE, SAP2000 and other versions of ETABS. A model on a network drive or a stick
(a drive letter) that is not connected is taken out too, and comes back at the end of the list with its drive: that ETABS stops there as well was not seen, and only our part is tested here.
One named by its server (\\server\...) is left in the list, so there the Tools menu may still miss CSI ProMax. Writing the plug-ins before the recent models was tried: ETABS then reads neither.

## CSI ProMax in SAP2000 26's Tools menu

SAP2000 26.3 takes no file from our line in its .ini, and then cannot open CSI ProMax. The repair gives the entry SAP2000 wrote in SAP2000v26.settings its file. The entry it
writes is, character for character, the one SAP2000 26.3 wrote itself on 2027-01-01 and opened CSI ProMax from; SAP2000 then started and opened CSI ProMax from its menu twice, with a normal close between (2027-01-01).
An empty list, as on a PC where CSI ProMax is new, gets the same entry in SAP2000 26.3; that first click is not seen yet. In another SAP2000 26 or later the .ini names
CSI ProMax then, and it opens only once SAP2000 was closed normally and started again. Other versions of SAP2000 were not tried.

## Springs of a SAP2000 model read live by find_instabilities

Read from the model file, as for a Run, springs on areas, frames, joints and solids were tried on RS2U's own file and on small ones. With the model open in SAP2000 the check asks
FrameObj.GetSpring and AreaObj.GetSpring (2027-01-02), which no running SAP2000 has answered yet, and does not see solids.

## Steps offered after a Run of a small model

Each step of a pushover or a history (fault 29, 2027-01-02) is right against SAP2000's own files of RS2U here, but the Run that makes them ready has not been tried with SAP2000 or ETABS open. Proven once PUSHX and LMH of RS2U offer their steps on the PC.

## Every combination of a SAP2000 concrete column after a Run

The way is proven by a script in SAP2000 26.3 (model DM, ACI 318-19): designed for one combination at a time, its column table has the rows of its own form. The Engine's own Run that does it has
not been tried yet, nor another code, nor a section to be checked (PMMRatio). A model that would take over 60 s lists the governing combinations only, and the Run says so. Beams list the governing ones.

## SAP2000 20 to 26.2 saved in their own version

Since 2027-01-02 a change is written into the file's own version, each record in the format that version's own files have (Seeds/formats-sap2000.txt, learnt from CSI's example files). What is
written reads back here with the same tables. SAP2000 itself has not opened one yet, so every such save says so. Assumed: a record no file of that old a version has is written in the oldest format
seen; a frame's hinges in a file before 25.1 are placed one by one; a field the old version has not got is left out only when it holds what SAP2000 26.3 writes by itself, else the save names it.

## ETABS's design forms: what is not in its results

Not had, and shown as "-": the capacities in the interactive steel form (tension, compression, bending and shear, F102 of the full test of 0.5.3). ETABS 23.2 gives them in none of its tables, in no API
call and not in the model it saves after the design (looked through record by record, 2027-01-02: it holds the ratios, the forces and the equation's name). They would have to be worked out by every steel code's rules.
The course of a ratio along the member, and the blue points of the combinations' forces in the interaction window, are not in them either.

The displays and windows made from the pictures of 2 January 2027 (composite beams, joists, connections, composite columns and walls) show what ETABS's tables hold. Not in them, so said or shown as "-":
Pier D/C Ratios of a pier that was designed, Pier Edge/Boundary Zones Widths when the table leaves them empty, a connection's plate, weld and bolts and its single checks, a pier's flexural combination, its moments and
its shear strength, a spandrel's shear strength, and the combinations of a composite column other than the governing one. ETABS's tables round a pier's shear bars: the picture has 625.00 where the table's 0.63 gives 630.00.
The names of the boxes' values in the titles of Yield Stress and End Reactions, and the titles of Identify Failure for composite columns, are written from the others' pattern: no picture has them.

Built, not seen in a Run yet (2027-01-02):
- Every combination of a concrete column after a Run with ETABS (F92).
- The Interaction button (F104): read from the run copy ETABS saved after its design, all ten points the picture shows are equal to its own window. Seen for one section with its bars worked out (ACI 318-19);
  not for a section to be checked, a round one or another code. The run's own save, and the time it takes, have not been seen. A saved model over 40 MB is not read, and the Run says so.
- Acceptable Designs of a member with an auto select list (F103): ETABS designs the run copy with each section of the list, and its own summary table gives the ratios. SetAutoSelectNull and SetDesignSection
  have not been tried in ETABS. A member is left with its chosen section only when its own section does not give its ratio again or the table names another section. The order of the list is the auto select list's, and
  a composite beam is taken as acceptable up to a ratio of 1. A list that would take over 30 s, or members times sections over 3,000, is left out, and the Run says so; so is a Run that keeps the program open.

## Plane elements in the check before a Run and in a drawn section cut

SAP2000 26.3 analysed RS27, whose Plane elements stand in X-Z with joints nothing holds along Y, without a word, so the check no longer stops there (F114). Plane elements in a slanted plane were not tried and are still named.
A drawn section cut through a Plane element puts the forces of its third and fourth joints at the joints that keep the element in balance, not as SAP2000's table names them; SAP2000's own window of such a cut was not seen.

## SAP2000's templates: what was added on 2027-01-02

- Pipes and Plates: the components beside Straight Pipe, and Close Ends, are built from the sizes in their forms. The surfaces and their free edges are checked here; the way SAP2000 divides each one into areas was not compared.
- Underground Concrete's Riser added to an open model equals SAP2000 26.3's own save (S9ug) in joints, areas and loads. In that save the self weight pattern SELF stands in DEAD's place; the Engine keeps the model's own DEAD beside it. The other types added to a model, and any type placed away from the origin in a new model, were not compared.
- Edit Grid: a line that is moved takes the joints on it along, and joints between two lines move in proportion. SAP2000's own rule for the joints between the lines was not seen.
- The "+" beside a section list defines one of the plain shapes by its sizes. Solid Models' "+" gives SAP2000's Solid Property Data, and a material by the "+" in it.
- A curved floor edge that is split: each half has its own curve through the middle of the arc (a spline or Bezier edge becomes two multilinear ones). ETABS's own Split Shell Edges on a curved edge was not seen. Also not seen in an ETABS save: a Bezier floor edge, a wall with another curve than a circular one, and a curved floor or wall edge made straight again.

## SAP2000's displays pictured on 2027-01-02

- **Aluminum and cold-formed details sheets** (AA 2015, AISI-16) have SAP2000's blocks in its order down to where the pictures end. What lies under that, and the forms of other codes, was not seen. Values in none of SAP2000's tables (buckling constants, brace places, net lengths) show "-".
- **Flex. Details and Shear Details of a concrete column**: the design forces and capacities are in none of its tables and show "-".
- **Links' force diagrams**: one even force is written once, at the J end, as pictured; values that differ along the link and envelopes were not pictured.
- **Show Influence Lines** needs a model with moving loads and SAP2000's own influence values: its form is not built yet.
- **Show Paths**: the form is as pictured. On the view, the side a positive offset goes to (the right of the path's way), the loading points (the path's own discretization) and what All Connections draws (a line from each point to its frame) are ours, not seen in SAP2000.
- **Assign Path**: as pictured. The Engine keeps one eccentricity for a whole path, and the form says so when another is given.
- **Update All Generated Hinge Properties**: SAP2000 acts at once without a form; here the line says that SAP2000 makes the generated hinges again as it takes the model in. Not held against a changed hinge.
- **Asolid stresses as arrows**: the tick is as pictured, the arrows are drawn as ETABS draws its own, in the plane of the element; not seen in SAP2000.
- **Interactive Design in ETABS** of steel, composite beams, composite columns and joists shows the first design output at once, as the concrete one is pictured; the others were not pictured.
- Modify Undeformed Geometry, Scaled Mode Shape, in ETABS: the Engine takes the mode that is asked. ETABS 23.2's own two saves of it (MG2 mode 2, UG1 mode 1 along X) hold the deflected shape of Dead, the case in the form's other list, scaled to the 12 mm, and not the mode's: MG2's joints all go down 8 to 12 mm. So the two programs' joints differ there. The direction is as ETABS has it: along X, the joints move in X alone. The run's table rounds a mode's displacements to 0.001, so the moves are right to about 1% where the mode is largest.

## SAP2000: deleting what a staged case names (2027-01-02)

- A frame, area, solid, link, cable, tendon or group that is deleted takes its operations in staged cases with it. A stage left with no operation stays, with its duration. SAP2000's own save after such a delete was not seen.
