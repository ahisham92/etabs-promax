# What the Engine writes without a save of the program to compare

Ahmed 2026-12-23: things that wait for a save of ETABS are built from what we have, and kept apart from the proven ones.
Each item here is written into the program's own file from its other saves, its tables and its text files. The save says
so ("Not proven: ..."). An item leaves this list when a save of the program shows the same record.

| What | Built from | What a save would show |
| --- | --- | --- |
| Section Designer: a steel shape turned (ROT); an L of another size than the seven of SDALL and SDBAR; a wall's or a polygon's own bars by their number; the bars of a polygon drawn counter-clockwise; bars at the ends of a line or an arc; the Other design type on a steel | SDALL and SDBAR: a turned steel I's record, area, inertias, plastic moduli and shear areas are ETABS's, its torsion constant is 2.6% under ETABS's. The torsion constant of one L in seven is a fifth less than the rule gives, and no reason was found | A steel I turned 15 and 45 degrees and its torsion constant, for the mesh ETABS uses there; the others drawn in ETABS and saved |
| Steel Connection Design preferences: bolt sizes, gaps, spacings, weld and plate settings on every list but Beam-Beam Partial Depth, and its two coping depths | Partial Depth's own rows, seen in ETABS's form and saved (CP1); the record's own names | One changed value on Beam-Column and on Column-Footing, and dct and dcb set apart, OK, save |
| File > Import > .DXF File: a floor plan's Joints, Columns (blocks), Openings, Layer A and B Strips and Tendon Layouts, a Global Up Direction other than Z, floors from 3D faces and older polylines, and the unit of Ignore Lines Shorter Than in a model not in mm | The Draw menu's own objects; a drawing's axis turned the short way to Z; CSI's help for the form (3D faces and polylines are floors or openings). Of a tendon a drawing has the plan only, so Tendon Data asks for the rest once, for all of them | One floor plan with an item on each layer, and one 3D model with Y up, imported in ETABS and saved |
| Slab rebar in ETABS's .EDB on layer A or B | ETABS's own saves on layer Other, with a largest spacing (RB1) and with a number of bars (ULT4, ULT5); SAFE 20.1's own for the two layers | One of each layer drawn in ETABS Ultimate, saved |
| Steel I, angle, pipe and concrete trapezoid sizes ETABS was not seen to make: any in inches or a new one in metres; in mm very thin or small parts, or a trapezoid almost a rectangle or very wide | The rules that give ETABS's values in mm | The same sizes made in ETABS, their section properties. Shear areas can be 0.7% off (5% on a trapezoid whose bottom is a hair wider than its top), the torsion constant 1.9% |
| A steel I fillet radius ETABS was not seen to make | 456 sizes of SWEEP16 and SWEEP17: As2 within 1.2%, As3 within 1.7%, J within 1.3% (8% at a radius of 3 mm or less) | The same size and radius made in ETABS |
| A beam reversed with a second frame on its line (a DXF line imported over it) | ETABS's own reversed beams (X01, X02), each frame turned the same way onto the one new line | A second frame's beam reversed in ETABS |
| Live load reduction factor of a beam that has no concrete design record of its own (a file saved before ETABS made them) | The record ETABS gave such a beam in F01 (`samples/llrf-punch`), with this beam's section; its unbraced length ratios are left at 1 | The factor set on a beam of 00-base, saved |
| A tendon with no jacking: in a model without a transfer and a final prestress pattern (it loads nothing), and in any model not in kN and m | W07, where ETABS gave such a tendon its own jacking and fixed losses in kN and m: the same stresses turned into the file's units, and no load pattern where there is none | One tendon drawn in a new model in N and mm with no prestress patterns, saved: its load patterns, jacking stress, losses and minimum radius |
| A story inserted past some columns or braces of one label and not past others: those it runs past get a label of their own | ETABS parts the label the same way past a deleted story (ST2D, ST3D) and relabels the columns a new story stretches (S02) | One label over two stories on several levels, a story inserted between them |
| A frame release changed or taken away | The records of releases given (ST1, all six directions) | One release changed in Assign > Frame > Releases and one taken away, saved |
| A rebar the model has given another weight or A, a material another grade, and any new value of a tendon's | The fields a new material is given; ETABS's own saves of E, of a strength and of a steel's and a concrete's weight, U and A changed (38 of series 2, 145 to 147, RN2, RN10) | Each changed once in Define > Materials, saved |
| A line spring deleted | ETABS's own delete of a point and an area spring (RN9): the later places come down one | A line spring deleted before one a beam has |
| A new multilinear elastic or multilinear plastic link with no nonlinear direction, and a friction isolator with other directions than U1 and U2 | ETABS's own damper and Wen link with nothing nonlinear (LC0), and its multilinear and three-direction friction links with nonlinear ones (GP4) | Each made in ETABS with no nonlinear direction, saved |
| A load pattern changed to or from Pattern Live - Auto: its load case stays as it is | ETABS's own new one (LC0), with a multi-step case; it added another such case at each table edit (LC2) | The type changed in the Load Patterns form, saved |
| A material deleted that comes before one that bars, a deck, a composite wall, a tendon or a drawn section (Section Designer) use | ETABS's own delete before a frame section's and a slab's material (RN3, RN9): the place came down one | A material deleted in ETABS from a model whose bars and deck use a later one |
| A load pattern deleted that comes before one a tendon is stressed in | ETABS's own delete before a pattern that loads, cases and the mass source take (E3, F1, F5): the place came down one | Such a pattern deleted in ETABS from a model with a tendon |
| A layered slab or wall in use changed back to one thickness | ETABS's own layers put on one (GP8), the other way | The same changed back in ETABS, saved |
| A constant modal damping ratio on a direct integration time history (linear or nonlinear) in ETABS | The two fields a modal history and FNA keep it in (GP3b, 2026-12-23): kind 4 and the ratio. ETABS's own direct histories there have none (0 and 0) | Load Case Data > Modal Damping, Constant 0.03 on a direct integration case, saved |
| A load pattern on a time function in an ETABS time history, instead of an acceleration | An acceleration's load on a function (C04, GP3b), of the load type a pattern has in every other case | A linear modal history of Dead on a function, saved |
| P-Delta or large displacements on an ETABS nonlinear direct integration history | The field a nonlinear static case keeps it in (CPM-NLS, FS06) | Such a case with P-Delta, saved |
| A modal, buckling, FNA or direct history case in ETABS that starts from a nonlinear case; any case that starts from a time history | A linear static and a nonlinear static case that start from one (SWEEP17, G5a) | One of each with "Continue from state at end of nonlinear case", saved |
| A hyperstatic case of an ETABS model given another base case or scale | The fields a new one is given (H01) | The scale changed to 0.5 in ETABS, saved |
| A story added above a design strip | ETABS's own delete of one (STS2): the strip counts its story from the top, as a joint, a beam and a tendon do | A story added in ETABS to a model with a design strip under it |
| Walls and sloping floors on or past a story deleted with Keep Existing Structure at Story; auto loads, strips, gauges and design overwrites of that story, given to the story above | Columns, beams and a level floor kept so (ST2K, ST3K): new plan points below the story above, new labels | One wall over two stories and a wind load that ends on the story, the story deleted so and saved |
| Keep Existing Structure at Story on the top story: refused, with no story above to keep it on | none | The same delete on the top story, saved |
| A beam drawn from the other end along a line another beam stands on | ETABS's own reversed beams (X01, X02), which stand on a line of their own | Such a beam drawn on another story, saved |
| A curved beam that goes up or down with its story | A straight beam's ends (33 of series 2, R16); every point of the curve by the same change | A story's height changed in a model with a curved beam, saved |
| SAFE 22.7: the old results cleared when a model that was run is changed (cases and combinations marked not run, the run's own ~LLRF pattern and case taken off) | ETABS 23.2's two pairs of one model run and then unlocked; two unlocked SAFE 22.7 files keep ~LLRF and the marks | One SAFE 22.7 model saved after its run, then unlocked and saved again |
| SAFE 22.7: an edge release given or taken off | ETABS's E1 and SAFE 20.1's area-edge-release.FDB, the same record | Edge 1 of one slab released for moment in SAFE 22.7, saved |
| A punching opening, rounded corner or null segment in an ETABS 20 file, and a rounded corner or null segment in SAFE | ETABS 23.2's own saves (F6-opening, F6-radius), whose records the older files share | One perimeter with a radius of 55 and a null segment, and one opening, in ETABS 20 and in SAFE, saved |
| SAFE: a punching check's specified support size and user effective depth | ETABS 23.2's own saves of the same record (P7: 600 x 500 at 15 degrees; U1: depth 180); SAFE's file has the same perimeter record beside the check | One joint with a size of 600 x 500 at 15 degrees and one with a depth of 180 |
| A user stress-strain curve on a rebar or a tendon (ETABS, SAFE) | The points ETABS saved for a concrete's, a steel's and an Other's user curve, which stand in the material's own curve and not in the part for its type | One rebar and one tendon with a curve of five points |
| SAFE: a slab in use made stiff, mat, footing, ribbed, waffle or a membrane, and a deck given another type or other values (SAFE 20.1 and 22.7) | ETABS 23.2's own changes of each (GP5b), in the same fields of SAFE's record | One slab made a mat and one ribbed, and a deck's slab depth changed, in SAFE, saved |
| SAFE 22.7 and 20.1: layers put on a slab or wall in use | ETABS's own layered slab and wall (L10 to L12). SAFE 22.7 has the same record; SAFE 20.1's older one has the same 50 bytes, all 0 in every file seen, where the count and the layers go, and the layer is written in ETABS 23.2's format: if SAFE 20.1's layer is another, it may not open the file, so each such save keeps `<name> (no layers).FDB` beside it, with one thickness in their place | A wall changed to layers in each, saved |
| Include Automatic Rigid Zone Area turned on: a concrete rectangle or circle (ETABS and SAFE), a wall (SAFE 20.1 and 22.7) | A wall's tick is ETABS's own (GP8, C RZY), and a real SAFE 22.7 file has 23 walls with it on. A frame section's has the same place in the form's table and the record's part of the same name, just before the drop panel; all of the 524 seen have it off | The tick set on one rectangle, saved |
| A ring of bars in a rectangle | A circle's own bars (pattern 2 in every circle, 1 in every rectangle), drawn inside the shorter side | A rectangle given Circular bars, saved |
| An auto select list that is new, or that a section is made into | The programs' own lists of a new model (A-LatCol, A-LatBm), whose record is a section's with no outline and no bars; its start is the size of middle area where none is given | One new list of four sizes, saved |
| A material made another type while sections use it: they go on a copy of the material as it was (ETABS and SAFE) | A copied material and a section given another material, each written already | The same steps by hand, saved |
| SAFE: a material's curve made User Defined with no points given | The curve the program worked out for it, which its file holds beside the user's own | Convert to User Defined on one concrete, saved |
| A slab or wall of a steel or other material that is not a concrete | The place in the material list a concrete one has | One slab in a steel material, saved |
| A diaphragm added to a model ETABS has deleted one from | ETABS's own added diaphragm (24 of series 2); the base keeps a deleted one's entries (RN3), which the new one takes | A diaphragm deleted and another added in ETABS, saved |
| A Spandrel or Slab design section cut on the left side ("Bottom or Left or Negative3") | A Wall cut on its bottom side and Spandrel and Slab cuts on the right, by ETABS's own table (GP10a) | One saved |
| A spandrel label deleted, and a pier label deleted while a frame has it or a later one: the frames and walls are left with none, a spandrel's overwrites go with it | ETABS's own delete of a group before another (RN3): every place after it goes down one. ETABS refuses the delete while a wall has the label and does it once the wall is set to None (GP10b); a pier before others, with overwrites on all (IU4) | A spandrel deleted with a wall, a beam and overwrites on it and on a later one; a pier with a frame on it |
| A diaphragm deleted while joints or user loads have it: the joints are left with none, its user load rows go | ETABS's own delete of a diaphragm a floor is on, before one with user loads (IU2) | One deleted with user loads and a joint on it |
| A composite wall whose two plates, or whose total thickness and tie bar spacing, are not the same: which field is which | The order of the values in ETABS's own text file; every save we have has them equal (W01, X01, Y01) | One with every size different (IU7 of scripts/IU.cs, not run: no PC) |
| A story added under a column that stands on a support | ETABS's own story added under columns (S02), whose loads stay on the joint below; the support stays there too | ETABS's table adds no story to a model with objects (GP10c): one added in its form |
| A joint that a load case watches deleted: the case then watches none | A case that never had one (0). ETABS itself gives the case another joint without a word (GP10e: point 1 at Story2), which the Engine leaves to the engineer | ETABS opening such a case and running it |
| A group deleted before one a performance check or a stage takes, or while they take it: the checks and stage operations on it go with it | ETABS's own delete of a group before one a section cut takes (IU1, IU4) | Such a group deleted, saved |
| A design code picked that ETABS did not pick in a save we have: SJI 100-2020 for joists, Chinese 2010 for concrete, walls and slabs, Eurocode 2-2023 for slabs, the KDS 14 20 00:2022 and the ACI 530 table for walls, CSA S16-09, Chinese and KDS 14 31 80 for composite beams, and the Chinese codes and SP 16.13330.2011 for steel. Every other code of ETABS's lists was picked once (PR00 to PR28, 2026-12-23) | ETABS's own picks: only the code's name changes, every code's values are in the file already. ETABS's own tables did not take these | Each picked once in its form, saved |
| ETABS design preferences said to be "not proven" in `Seeds/design-preferences-etabs.txt` (the seventh column): picks and numbers ETABS's tables did not take in PR00 to PR28, most of them of the codes in the row above | The place of the item beside them in ETABS's record, and its order in the form. The other preferences are proven: the 34 saves read as ETABS's own text and tables say, and every one of them is changed, read back and put back | Each at a value of its own, set in the form, saved |
| ETABS design preferences written since 2026-12-24 at a place no save shows: the Chinese steel code's Ignore b/t, Beam Flexo-Compression, PhiB and grade; plastic strain of SP 16; SC of CSA S16-24 and A23.3-24 and the framing type of A23.3-24 (SC of S16-19 is proven, 2026-12-31); GammaS of the TCVN concrete codes (SP 63's is proven, 2026-12-31); the Chinese slab stresses at the extreme fibers | SAP2000's own steel record has the same items in the same order with the same starting values (DS00 to DSC2); CSA's SC and framing type stand where the other codes' category and type are, with ETABS's own starting value (4, SC3, and 1, Ductile); GammaS and the slab stresses are the words ETABS's text has for those places | One save of each changed in its form |
| ETABS design preferences its .EDB has no place for: Phi Steel and Phi Concrete of CSA A23.3-19 slabs (ETABS's own save loses them; its text file has them, PR09), and the Chinese slab code's smallest negative and positive rebar ratios (its table shows 0 for both, and no number of ETABS's record is 0, PR10) | The two Phi go to ETABS with the text file. All four are put into ETABS through its own tables at the Engine's Run, read back, and named in the Run Report when ETABS does not take one (not tried on ETABS yet). They are in the .EDB as lines of File > Comments and Log that start with "CSI ProMax design value": ETABS keeps those lines but designs without them, the Engine reads them back when it opens the file. The save's note names them. ETABS keeping such a line through its own save was seen with other comments (E8), not with these. ETABS drops them each time it saves, so no file can hold them for it; a model opened in ETABS itself, not by an Engine Run, takes them with the assistant's `put_back_design_settings` (2026-12-30) | One save with the two ratios changed in the form |
| ETABS design overwrites of a frame that has no design record of its own yet (concrete, steel, composite beam, composite column); its place in the program's list of steel or composite items when the frame has more than one. A slab's rebar material for design | The record is ETABS's own of a frame with none (OW00 to OW19), with the values given; the material by its number as elsewhere | One beam, one column and one slab with none, given one overwrite in ETABS |
| ETABS design overwrites set back to the program's own (every kind) | What ETABS saved for frames, piers and spandrels nobody had overwritten | One of each set, then cleared, saved |
| ETABS composite beam overwrites Cover Plate, its width and thickness, and the largest and smallest depth and width | The same rules as the items beside them, whose values the saves show | One composite beam with a cover plate and depth limits |
| ETABS pier and spandrel overwrites Design, Seismic, Consider Vc and Ignore Beneficial Pu at No | Yes is -2 in OW03 to OW18, and No is -1 wherever a save shows both (concrete frames, slabs, Check Comp Block Depth) | One pier and one spandrel with each at No |
| The first design overwrites of a pier or spandrel the Engine has just given to walls, columns or beams, before ETABS has worked it out | Its section worked out from them. Ours equal ETABS's own where a save has one: over 4,000 piers of one wall or several, a pier of a wall and a column (edits3/205), a column alone (127), spandrels of one beam (FS18, design-full) and of one wall (GP10b). A pier with a wall 0.06 mm out of plumb (J05) has each value at its bottom and at its top, so a wall that leans more is written the same way. Not in a save: several beams in one spandrel, columns alone, a wall with a sloped top or bottom or with three corners, and corner thicknesses, taken as the mean along each edge | A pier given to a wall and an overwrite set in the Engine, opened and saved in ETABS |
| The first design overwrites of a spandrel in a model that has none | A spandrel's record after its table is applied (OW04, OW11, OW18), one for each section as the piers' (IU0) | One spandrel in a model not yet designed, given an LLRF, saved |
| A model's only pier label, spandrel label or diaphragm deleted | What ETABS holds in a model that never used any: one P1, one S1 and one rigid D1, on nothing (over 200 saves). It closed itself when its last ones were deleted (IU5), so the last one is left as that and the save says so | The file opened and saved in ETABS |
| ETABS design strip's covers set back From Preferences | A new strip's covers, which ETABS's own strips have | A strip with user specified covers put back |
| ETABS pier overwrites Design/Check at Check, section types Simplified C and T and NEHRP, and the ductility grade under the Chinese code. The sizes, sections and material are proven (OV00 to OV02) | A choice is its place in the list with the sign turned, as Uniform is in Model-C | One of each picked, saved |
| ETABS composite beam overwrite Max Studs per Row | ETABS made 1 of the fractions sent to it in OW01, OW08 and OW15 | OV02 |
| ETABS concrete overwrites of other countries' codes: Tan(Theta) but for a beam under Eurocode 2-2004 (ETABS took it there, 2026-12-31); crack analysis, bar sizes and ribbed bars of SP 63; exposure class, cement type, short or long term, Ks and Kc of Eurocode 2 and Italian NTC; and, but for a column under Eurocode 2-2023, Kr, KPhi, the curvature coefficients and the creep ratio | The place beside the items ETABS did take, in the order of its form (PR08 to PR28). ETABS's own tables gave these back empty | One beam and one column with each set in the form, saved |
| ETABS overwrites written since 2026-12-24 at a place no save shows (75 fields): the Chinese concrete items (transfer, column type and location, grade and detail, energy dissipation, torsion, gravity and magnification factors); 34 steel items (the element and transfer types, the seismic, Beta, Phi and Gamma factors and grade of the Chinese codes, SP 16's Ry and curves; the buckling curves YY and ZZ are proven for EN 1993, Italian NTC and IS 800 only, and the curve LTB, za, zs and the C1, C2, C3 method for EN 1993 and Italian NTC, set through ETABS's own API on 2026-12-31); a composite column's two buckling curves; a composite beam's plate strength, walking speed and long term live load ratio; the Chinese pier and spandrel factors and yes or no items; the composite walls' plastic axis, step, protected zone and concrete modifiers | SAP2000's steel and concrete records have the same items in the same order with the same starting values (DS00 to DSC2); a composite column's record has the same run of factors with values (OW46); the empty place between two named ones, in the order of ETABS's table; the starting value its description gives (200, 30, 0.45, 0.35). Each is written, read back and taken off (`edb save: every ... item no save shows`) | One frame and one wall with each set in the form, saved |
| ETABS steel overwrite Connection Type of an intermediate moment frame (AISC 360, KDS 14 31 00); Italian NTC's section classes 3 and 4 | ETABS shows BUEEP-4E for an IMF where it shows RBS for an SMF, in three saves of 2026-12-31, all at the first number of the list. The other numbers were not seen, so the Engine still names them by the SMF's list. Italian NTC's first two classes are a0 and Class 2 | One IMF beam with each connection type picked, saved |
| ETABS overwrites its .EDB has no place for: the crack factor kw of Eurocode 2-2023 (beam and column) and a composite beam's own slab widths left and right with their conditions. ETABS itself drops them as it saves: the numbers it was given are nowhere in its files (PR12, OV03 to OV06) | Put into ETABS through its own tables at the Engine's Run, read back, and named in the Run Report when ETABS does not take one (not tried on ETABS yet). In the .EDB as lines of File > Comments and Log, as the preferences above, and named by the save's note. A composite beam's brace and added stud section counts are not typed: ETABS counts them itself. ETABS drops them each time it saves, so no file can hold them for it; a model opened in ETABS itself, not by an Engine Run, takes them with the assistant's `put_back_design_settings` (2026-12-30) | A Run with one of each, and the same file saved again by ETABS |
| ETABS Concrete Shell Design preferences (Eurocode 2-2004, the one code it has), written since 2026-12-30 | The record's own order beside the table and the text ETABS wrote of the same models: every value agrees in 34 saves, all at what ETABS starts with. ETABS 23.2 opened a file the Engine wrote with every other item changed and its table showed each as written (2026-12-31). Multi-Response Design is proven for its first three choices (ETABS Ultimate 23.2 saved each, 2026-12-30: Envelopes 1, Step-by-Step 2, Last Step 3); the two "All" ones follow the list's order. ETABS's own table says "Step-by-Step - All" of a file with Last Step | A save with each of the two |
| ETABS combinations picked for the design of joists, composite columns and composite beams while built; frame design procedures Concrete Frame, Steel Joist, Composite Column and No Design (their word in the .e2k, which an export leaves out and names; the number is ETABS's own in a designed model) | The place and number of ETABS's own default combinations (DJST1, DCmpC1) and of its designed frames. Steel, concrete, composite, wall and slab combinations and the Steel and Composite procedures are proven: 81 lines of its own text read the same | One of each picked in the form, saved, with its .e2k |
| ETABS combinations for the slab design's Service Initial, Normal and Sustained checks and the concrete frames' Crack Width; Lateral Bracing (point and uniform, steel and joists), a composite beam's strength and construction bracing and its sections with studs; the design section and number of layers of the Concrete Shell overwrites (their covers and shear design are in the .EDB as ETABS keeps them, proven 2026-12-30); composite design groups | ETABS's own tables of them, all of which it can import, but no save with one. They go with the .EDB in its Comments and Log, and into ETABS through those tables at the Engine's Run, read back. ETABS Ultimate 23.2 saved one composite beam's bracing and stud section on 2026-12-30: they are in its overwrite record (top flange and relative distances seen only), and its form takes them only with "Bracing Specified" and a user stud pattern. The Engine does not show them from there yet; the file keeps them | One of each set in ETABS, saved, with its tables; bracing of the bottom and both flanges, and by distance |
| A general pier section deleted, or given another base material | ETABS's own added sections, taken off again: the file is then as ETABS saved it | One of each done in ETABS, saved |
| A Chinese pier's end column depth and thickness and its middle zone reinforcing ratio | Written at the last three numbers of ETABS's pier record, in the table's order: the only three that no other item of the pier tables has, 0 in every save | One Chinese pier with the three set in the form, saved |
| Design overwrites in the exported ETABS text (.e2k): the words of 99 of ETABS's own saves are used (3,291 checked, the same). A word seen under one edition is also used for its sister editions with the same item | The export names every overwrite whose word ETABS's text has not shown | An ETABS import of an exported .e2k with overwrites, and its table compared |
| The units of a composite beam's stud capacity and a steel frame's za and zs in ETABS, and of a fastener's eccentricity in SAP2000: the programs' own tables name none | Taken as a force and as lengths in the file's units. A composite beam's driving force is pounds in every file (ETABS's own is 65 in files of three unit sets) and is never converted | An ETABS file in kN, m with a stud capacity, and ETABS's design detail showing the capacity it used |
| ETABS composite column TrColType and ColLoc under the Chinese code; Italian GammaOV, which ETABS's units treat as a stress | The place ETABS gave them, though its table showed the pick before the one asked for | One of each picked in the form, saved |
| A material the model has made another type, given another colour, viscous damping, nonlinear data, acceptance strains, its own stress-strain curve or time dependent values (ETABS and SAFE, 2026-12-23) | The fields a new material of that type is given and the reader takes them from | One material changed in each tab of its form, saved |
| A frame section the model has made another shape, given other modifiers, another material, notional size or steel sizes; an auto select list given other sizes (ETABS and SAFE) | A new section of that shape and size put in the old one's place with its name; the list a new auto select section is given | One section of each changed in its form, saved |
| A steel channel or tube as a frame section (ETABS, SAFE); its shear centre and warping constant most of all | The shape number and values ETABS gives both drawn alone in Section Designer (SDALL), in the fields of a steel I and an angle | One of each made in Define > Frame Sections, saved |
| A Concrete Tee or L column in ETABS's own file with other than 3 x 3 bars; one whose web tapers and has Ignore Flange, its area | ETABS's own tees and Ls (`TEEL`, TL1 to TL4), which the Engine's equal field for field: plain, resized, tapered, mirrored, Ignore Flange, a beam, and a column of 3 x 3 bars. More bars go evenly between the corner ones, in the same order; the area is the web's below the flange, as where the web does not taper | A tee column with 5 x 4 bars, and a tapered tee with Ignore Flange ticked when it is made |
| A rebar size given another area or diameter, a tendon section another strand area or material (ETABS and SAFE) | The numbers a new one is given | One of each changed, saved |
| A design strip moved to other points | The strip taken off and drawn again under its name, with its overwrites and its GUID | A strip's end moved, saved |
| Live load reduction by ASCE7-95, AS/NZS 1170.1, GB 50009-2012, Hong Kong 2011, IS 875-1987, NBCC95, 2005, 2010 or KBC 2009 | The form's list, by whose order ASCE7-05, ASCE7-10, Eurocode and UBC97 are numbered in ETABS's saves | The code picked, OK, saved |
| Localized floor meshing turned off | The second byte beside the merging's own, 1 in every file | The tick taken off, saved |
| SAFE: Set Analysis Options (mesh, SAPFire, design and response recovery, cracking's source and spacings) and the two inclination tolerances | ETABS 23.2's saves of each option (edits3, tables-b); SAFE's file holds the same records with the same values | Each form with one value changed, saved in SAFE |
| SAFE: the slab design preferences' bar size, inner layer, slab type, user stress limits, strength ratio at transfer and live load fraction | The record's order beside the covers and tendon distances, and its values in every SAFE file (#6, 2, 2, 0, 0.8, 0.5: the form's own) | The six changed one at a time in SAFE, saved |
| A pier or spandrel label changed on a frame, a diaphragm changed on a joint | The place each object's own label is kept in, by the labels it has; 0 is what an object with none holds | Each changed and taken off, saved |
| A floor's mesh option Rigid Diaphragm and Mass Only (ETABS and SAFE, 2026-12-24) | Field 40 of the area is 0, -2, -3 and -4 for the form's other four options in its order; -1 is the number between. AS1 did not take it through ETABS's tables | Assign > Shell > Floor Auto Mesh Options, that option, saved |
| A wall's or sloped area's local axes turned (ETABS and SAFE, 2026-12-24) | The angle's field, and the three axes in the record turned about axis 3, as a slab turned in plan has them | A wall's Local Axes at 30, saved |
| SAFE 20.1: an area's auto edge constraint turned off; thickness overwrites by corner (2026-12-24) | The field that is 1 in every area of RC-PN and 0 in ETABS's save (A11); the four numbers, all 0 in every area, at the place ETABS keeps them, with no kind before them | Each given to a slab in SAFE 20.1, saved |
| SAFE: a column whose top is moved in plan with its support, loads and groups | SAFE 20.1's own save of a column's top moved (safe20-edits4/12): it is a brace under the next brace label | Edit > Reshape of a column's top in a model with groups, saved |
| Floor cracking taken off a frame or an area; an area's joint offsets in its own axes | An object never considered, which has no such record (AS1a); the frame's own axes word, and the area's record in global axes (AS1a) | Assign > Shell > Floor Cracking set back to No; joint offsets given in Local, saved |
| A frame's floor meshing option (ETABS: left out, and back to Program Determined; SAFE 20.1 and 22.7: all of it, 2026-12-24) | ETABS 23.2's 22 steel examples: the byte that is 1 on exactly the frames whose own .e2k says FLOORMESH "Yes", 0 on every other frame of every save. The byte after it is 1 on all of them, and SAFE's table says Include in Mesh of RC-PN's frames, which have 0 and 1, so it is the choice itself. The .e2k word for a frame left out, FLOORMESH "No", is in no file either | Assign > Frame > Frame Floor Meshing Option on one beam: left out, saved; then Program Determined, saved |

Still not written into the program's own file: slab rib locations (ETABS did not take them through its tables in AS1; on a SAFE model they stay beside the .FDB, go into the .f2k and are named at the save); a turned polygon or line of bars and the Caltrans shapes (no save shows them); and bars along the sides of a tee, an L, a box,
a cross and a sector, which ETABS itself drops as it reads its own .e2k (SDBAR): the Engine says so, and to draw them as bar shapes, which it keeps.

Proven since (2026-12-23, ETABS 23.2 on Ahmed's PC):
- Every assignment and object load of ETABS's own three saves of them (AS1a given, AS1b changed, AS1c taken off, on 26 frames, 27 areas and 69
  joints of 00-base): the Engine writes each save from the one before it, equal field by field (EdbAssignKindTests). All 63 sets of joint
  supports, frame and wall meshes, end and joint offsets, insertion points, column splices, rebar ratios for creep, tension and compression
  limits, material overwrites, floor cracking, thickness overwrites, edge releases with their stiffnesses, a wall and a floor made openings,
  loads in every direction and a second load beside a first.
- Links from the link form with two or three nonlinear directions: damper, Wen, multilinear elastic and plastic (Kinematic and Takeda), and a
  friction isolator with U3 and U1's damping (GP4). A multilinear plastic link with another hysteresis type is refused by name.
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
- A 3D model's .dxf lines on a column and a beam that are there, and a new brace: as ETABS's own import (W32): no second frame, the beam at insertion
  point 8, the base joint pinned.
- An L: the torsion constants of all seven sizes are ETABS's. On one, 600 x 500 x 150 x 200, ETABS leaves the left column of its mesh out,
  which makes it a fifth less.
- The shear areas of a drawn section: ETABS's rule is found (SdShapes.ShearArea) and gives its own values to the last digits on every shape of
  SDALL and SDBAR, upright, turned by any angle and several together, and on E9's mixed section; a steel pipe's are within 0.006%.
- A concrete shape turned by any angle: ETABS's record and values; the torsion constant is within 0.1%.
- One concrete rectangle to be designed, or wider than deep: ETABS's own two (NP-SD-DESIGN, NP-SD-WIDE) have our values.
- Section Designer: every other shape (concrete rectangle, circle, tee, box, pipe, cross, straight wall, sector and polygon; steel I, channel,
  tee, angle, tube, pipe, plate, rod and arc; one bar, a line, rectangle, circle and arc of bars; reference points, lines and circles),
  several together, a rectangle and a circle with bars of their own, and the composite column and Other design types. SDALL holds ETABS's own
  record of each, which ours equals, and ETABS opened nine of our sections and saved them unchanged (NP04). Area, inertias and
  plastic moduli are ETABS's; the torsion constant is within 0.5%.

Strain gauges are in the .EDB and the .e2k as ETABS 23.2 Plus saved them (GA1 and GA3 on Ahmed's PC, 2026-12-23): every direction
and kind, record for record. Only a gauge with no property is not proven, and the layout of the two forms.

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

Proportional damping by a period or frequency ratio of a mode is as SAP2000 saved it in both direct histories (CD1, 2026-12-23). A
modal history's and the additional modal damping use the same record, and the save says they are not proven.

Consider Collapse is as SAP2000 saved it for groups, joints, frames and areas (CD2, CD3). A solid or a link to remove is written by
SAP2000's order of object kinds and said to be not proven; a cable or tendon is refused by name.

Forms built without a picture of the program's own: SAP2000's Consider Collapse, and the
tendon Quick Start's Parabolic 2 to 4 and circular shapes; ETABS's At Angle(s) grid lines (length and label).
SAP2000's Integration Parameters of a time history in the frequency domain too (its values are as
SAP2000 saved them, FD1, 2026-12-23).

A material made temperature dependent, or given other temperatures, is written as SAP2000's saves of one are (DB-TD-ST, -CO, -RB,
-TN, 2026-12-23). A material made plain again keeps its first temperature's values: no save shows that yet.

## SAFE 20.1's own file (.FDB)

SAFE was only ever seen saving the changes in Ehab's files (branch `ehab/safe20-own-saves`). These are written from the
nearest record: ETABS's save of the same thing where it keeps the same record, SAFE's own table or .f2k otherwise. They are
built one after another in one file by `Safe20UnprovenTests` (set `CPM_SAFE_UNPROVEN_OUT` to keep it), for someone with SAFE
20.1 to open once.

| What | Built from | What a save would show |
| --- | --- | --- |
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

## SAFE 20.3's own file (.FDB)

Written since 2026-12-30 as SAFE 20.1's file is. We have models of SAFE 20.3, but no save of SAFE's with one change in it, so **every** change
to one is said to be not proven. What it rests on:

- All but eight kinds of record have SAFE 20.1's format number. A changed file whose record is in a format SAFE 20.3 does not keep it in is not written.
- Fourteen kinds of change were saved into a real model and read back the same: a load pattern, a combination made and one deleted, slab and wall
  thickness, a material, a floor made, deleted and given another slab, a beam made, deleted and given another section, a floor load, a support.
- A floor ETABS exported has no support, no column and the loads from above in the same case. A new support, beam and pattern are made from what it does have.

What a save would show: each of these made in SAFE 20.3, one a file.

## A Run in another version, by text file

Built 2026-12-30, run in no program yet. The Run's lines name what the text file could not say. For SAFE that is the modal cases with ETABS's modes
and the response spectrum cases: no .f2k with one was seen. A newer SAFE opens a copy of the .FDB itself instead, with nothing left out.

## SAP2000 26.3's files and windows

Built from SAP2000's own help on 2026-12-23, then compared the same day with SAP2000's own files of one model (SF1: frames,
shells of four and five corners, a solid, a cable). The .dxf entities, the SASSI House file (byte for byte) and the saved
model settings (.sdbi, the whole model file) are the same, Capture Picture has its four items, and Advanced Report Writer's forms are
built from their pictures, with its .rtf of SF1d the same line for line but for SAP2000's licence line. The Straight pipe added to a model at the
origin has SAP2000's joints, areas and section. What those files do not show:

| What | Built from | What a save would show |
| --- | --- | --- |
| Export > AutoCAD .dxf File: a shell of more than five corners (cut into triangles), a five-corner one that turns inwards, links (a point at each end: SAP2000's API made SF1's link without the object, so it has none), a 2D view with its labels. The file is R12; SAP2000's is R14 with a longer header | SF1.DXF, the help's list of entities | One .dxf of a model with these, and one from a 2D view with labels |
| Export > SASSI House File: solids of two materials, so which column is the material | SF1d, whose one solid has material 1 | A SASSI export of a model with solids of two materials |
| New Model from Saved Settings or an Existing File: the first grid line each way stays, and a template's "Default" section is the file's first. A file with a link (SF1-link) and one with no grid lines (SF1) are both taken | The New Model help: "everything except the grids, objects, and assignments" | SAP2000's own new model made from one of these files |
| Pipes and Plates' Straight pipe placed by Locate, in a new model or an existing one | SF1-pipe, the pipe added at the origin: the same joints, areas and section, and no grid lines of its own | The pipe added with a place and a turn |
| Advanced Report Writer: how sections, texts, pictures, a cover page and a contents list stand in the .rtf, the .txt and .html reports, the list's words for items other than tables, the column widths of other tables, and the lengths and middles SAP2000 adds to tables other than frames and joints (left out). Its table formats and named reports are the Engine's own files, as SAP2000's .fmt is binary; Access .mdb files are refused by name | SF1d.rtf's own styles, the pictures of the forms | One .rtf with each kind of item, and the same report as .txt and .html |

## SAP2000 26.3's own file (.SDB): loads, cases and objects

Written on 2026-12-23 beside SAP2000's own saves C1a to C2i (each read as SAP2000 exports it and written the same). What those saves
do not show is written from the nearest of them, and the save names it:

| What | Built from | What a save would show |
| --- | --- | --- |
| A Z grid line put below another one, or deleted | sap-cmd C01, one added above the last, and the X lines: in order of height, the levels' elevations "Z>>1", "Z>>2" numbered again and the counts one up or down | A Z line added between two in the Grids form, and one deleted |
| An area whose edges cross (a joint moved past a neighbour) | Areas with four corners in order; SAP2000 26.3 takes a crossed one off by itself when it saves, and the save says so | One opened in SAP2000 before it is saved again |
| Mass source: Specified Load Patterns ticked with no pattern in the list, or patterns in the list and not ticked | z007 and x032: the tick has a place of its own beside the number of patterns | One of each |
| A frame or area section's notional size None | v026, v122: Auto is 0 and User 1, so None is taken as 2 | A concrete section with Notional Size None |
| A foundation property deleted while foundations are drawn; an object of a drawn foundation deleted | FD01 to FD04: a drawn foundation's record names its property, joints, areas and links by place | The same model before and after each delete |
| A joint's added mass, by mass or by weight, in its own axes | x053 and Q1p: the same in GLOBAL, whose record names the system by its place; -1 is a load's own axes | Joint Added Mass with Coord Sys Local |
| A joint deleted at or before one with an added mass, springs, a panel zone or a joint pattern value; a joint pattern deleted before one that joints have values of | x053, x054 and Q1s: those records name the joint and the pattern by place, as restraints do | The same model before and after each delete |
| A joint's panel zone with axes of its own and no link property; a link property deleted before one that a panel zone uses | Q4p: one from a link property at 21 degrees, connecting braces. SAP2000 put one by springs, connecting beams, back to the column's axes | A panel zone by springs that connects braces, at an angle; the same model before and after the delete |
| A link's or a section cut's axes by two joints, and an object's own centre as one of the two | AX1 to AX3: frames and an area by two joints, before and after one moves | A link and a section cut with their axes by two joints |
| A surface pressure on an area whose corners are turned over | S9ug: pressures on areas as drawn | The same area saved after Reverse Local 3 |
| A link reversed | N08: a frame reversed, its two joints changed places and its axes worked out again | One link given Reverse Connectivity |
| A hinge on a curved frame | Y1a and C2g, straight beams (SAP2000 did not take the curve row in C2h) | One hinge on a beam drawn as an arc |
| A hinge of a shear direction on a frame of another length than NQ's; a compression hinge on a short column that yields before it buckles; the yield curvature M/(EI) of a moment curvature hinge; hinges on steel shapes other than I, channel, tee, angle, double angle, box, pipe and plate; a circular interaction surface of the user's own | NQ1 to NQ4 (2026-12-23), every kind and its values the same byte for byte on the shapes they have | One of each |
| A tendon's prestress taken off a file that SAP2000 gave it | TQ3 back to TQ0: the same rows and records as the file without it | One taken off in SAP2000's form |
| A tendon deleted from a .SDB, with its loads, group places and layout | Frames and links deleted by SAP2000 itself: the later ones move down one place | One of two tendons deleted in SAP2000 |
| A hinge with a user specified force or moment put on a frame, and one that is symmetric | FH1: the hinge property itself, 123 and -124; SAP2000 opened F4 with it on a frame, showed its form and saved the same values (F4-R) | One put on a frame in SAP2000 itself, and a symmetric one |
| "No load drop" on a frame with a parametric concrete hinge, or taken off one with an interacting hinge of angles between 0 and 90 | NL1b to NL7: every other hinge kind, on and off, byte for byte | A concrete frame with a parametric concrete hinge, with and without the overwrite |
| A Chinese 2010 wind with its three building switches not all alike, or a circular building | C1b to C1e | The Auto Wind form with one switch changed at a time |
| A history's ground acceleration about an axis, or in another coordinate system | C1k: the same of a response spectrum | A time history case with Accel R1 and with Coord Sys CSYS1 |
| A history in the frequency domain, periodic, or with a padding factor other than 2 | C1j: a transient one | One of each |
| SAP2000's own vehicles beside HL-93K (HL-93M, HL-93S, P5 to P13, H and HS loads), and any at a scale other than 1 | P2 and P17b: SAP2000 itself turned HL-93K and P5 into general vehicles with their loads. The others are written that way with the loads of AASHTO LRFD 3.6.1.2 and 3.6.1.3.1, the AASHTO Standard Specifications 3.7 and Caltrans's permit loads. SAP2000 opened eight of them and kept every load (NP4 A01 to A05), but was not seen to work the loads out itself | Each vehicle added by its table, saved and opened again |
| The modes' frequencies, or fractions of them either side, added to a steady state or power spectral density case | NP4 A10: given frequencies added, which SAP2000 kept | One case with each of the two kinds |
| A frame deformation or target force load taken off or replaced | Q4e: a strain load taken off its frame, its record out of the list | Take one deformation load off a frame that has it, another frame keeping one |
| A constraint other than a diaphragm changed | NP4 C03 to C09: a new one of every other kind, and a diaphragm given another axis, a Weld as SAP2000 saved it (Q3d) | A plate or an equal constraint changed |
| A floor vibration set that is not Active | S02: an active one | The same set with Active off |
| A combination made Abs Add, Range Add or Linear Add while others use it | C1p and NP4 A06 and A07: ones made an Envelope and SRSS | One of each |
| A cable's material overwrite | A frame's own, kept at the same place of the same kind of record | A cable with Assign > Cable > Material Property Overwrites set to one material |
| A cable's property modifiers and added mass | A frame's own records (x048, Q3a): a cable is a frame in the file | A cable with Area, Mass and Weight modifiers 0.8, 0.5 and 1.2, and one with an added mass |
| A field of something the model has changed alone, where no save shows that one field changed (the save names each one). SAP2000 opened and kept 182 of them, in 35 tables, on 2026-12-24 (NP5): those are proven | The place SAP2000's own files read it from; only that value changes when the file is read back | The field changed in its form, OK, save |
| An aluminum or cold formed material made or changed to in the Engine, not from the library | SC1e: SAP2000's library 6061-T6 and A653 SQ Grade 33, with the typed values and the stress-strain curve that goes with them; an aluminum's shear strength is 24/38 of Fu until it is typed | One of each made with Define > Materials > Add New Material, User, saved |
| An area section made or no longer layered, plane or asolid | DB's and P15a's new sections, put in the old one's place (a shell or plate made another is proven, SC1g) | One section changed to each type, saved |
| A frame section changed to General, or the first General in a file with none; a steel I given a fillet radius | P7, a section changed to a steel I; the General records of the models that have one; P22g's fillets | One changed to General, and an I's fillet radius changed, saved |
| A load case given another type | A new case of that type (each from its own SAP2000 save), put in the old one's place, so combinations, stages and limit states stay on it | A linear case used in a combination made nonlinear static, saved |
| A solid given another name | As a joint, frame, area, group and section, which SAP2000 kept (NP5, 2026-12-24): the name alone, everything else names it by place | One solid with a load renamed, saved |
| An automatic ASCE 41-17 concrete column hinge's shear demand or reinforcement spacing typed; a Caltrans P-M hinge's number of curves | The place beside the ones HA1 and HA2 show | One hinge with each |
| A solid moved onto other joints | A new solid's joint volumes and centre (S02, S03), and the joints' lists of objects as a new and a deleted one's | A solid with one corner on another joint, saved |
| A link put on other joints | A new link's joints, length and axes (P19a) and the joints' lists of objects as a new and a deleted one's | A link with one end on another joint, saved |
| A section cut turned by two or three angles at once | P15f: cuts turned by one; the turns taken in the order of SAP2000's local axes angles | One cut with angles A 10 and B 10, saved |
| A tendon of several segments with one end moved off its joint | SAP2000 cuts a straight tendon's own line, from its start to its end, into equal pieces (SC2b to SC2e) | A parabolic tendon with one end 2 m above its joint, saved |
| A link's direct integration stiffness "Effective", its terms between two directions (U1R2...), and a linear direction in a Wen link | SC1a, SC1b and SC1k: every other link type and value, byte for byte; the two other stiffness words | One link with each, saved |
| A Sumitomo damper's product model other than User Defined, and its damping fluctuation coefficient other than 1 | SC3d and SC4b: the damper with User Defined and 1 (SAP2000's table import drops the coefficient); the models in the order the table's help lists them | One damper with a product model picked in its form, and one with a coefficient of 1.2, saved |
| A tube with a corner radius: its shear areas, about 1% off; a channel, tee, angle or tube with a fillet radius other than 14 mm; an angle's torsion where the leg along 2 is the thinner | SC1c: one of each, the same values as SAP2000's | More sizes of each |
| A frame's concrete design overwrites (ACI 318-19), changed or set back to the program | w006 to w008 for the values set; the program's own as a new frame of Model-B has them (N01 to N04) | Each overwrite set, then cleared, saved |
| SAP2000's design codes: 72 of the 96 in its tables are written. The other 24 are older editions SAP2000 26.3 itself does not take, and are refused by name. Four that SAP2000 opens under another code (Chinese 2010 and AASHTO Concrete 07 concrete, AASHTO LRFD 2007 and 2020 steel) are set again at the Engine's Run, with their preferences and overwrites | SAP2000's own SetCode took 58 of the names in its tables and 14 under another name, all saved (CSA A23.3-19 for CSA-A233-19), which the file then has (2026-12-24). A code change writes the name alone, as ETABS does (PR00 to PR07). The four open the same way from files that are SAP2000's own there, byte for byte (DOPN) | One file whose code the Engine changed, opened in SAP2000, for each kind; one Run of each of the four |
| SAP2000's design preferences: 1,525 of 1,570 have a place in the file. Proven for the 72 codes SAP2000 takes: every one the save's note does not name. Those it names are at the place a sister edition, ETABS 23.2 or the order of the record gives | SAP2000's own saves with every item given a value of its own through its tables (DS00 to DS94 and DSA1 to DSC2, `Seeds/design-places-sap2000.txt`; its `near` lines are the unproven ones): 4,819 values read as SAP2000 says them, none different. AASHTO Concrete 07 and the steel AASHTO LRFD 2007 and 2020 lose what is typed in their tables, so only their starting values are checked | Each `near` line's item changed in SAP2000, saved |
| SAP2000's design settings with no place in the file, on codes it takes: 8 preferences (steel AISC-ASD89 CmOption, CmTol, CbOption, CbTol; Norsok N-004 2013 NSInteractionMethod; concrete ACI 350-20 CDurability and Chinese 2010 ColDesign; cold formed Eurocode 3 MemberBucklingInteractionEquation) and 14 overwrites (IRC 112 Phief; cold formed Eurocode 3 MemberBucklingInteractionEquation; concrete shell ACI 350-20's 12) | IRC 112's Phief is lost by SAP2000's own save (DS81: taken in its table, nowhere in the file). Of CDurability, ColDesign and the preference MemberBucklingInteractionEquation the likely place is known (1087, 853, 464) but only the first word of each list. The others have several free places that fit. ACI 350-20's shell overwrites had no table in SAP2000 (DS13). All are kept in `<file>.sdb.not-proven.json` beside the .sdb, shown again on opening, and put into SAP2000 through its own preference and overwrite tables at the Engine's Run, each read back and named in the Run Report if SAP2000 does not take it. Opened in SAP2000 without the Engine, the file is without them; the save's note says so. Looked for again on 2026-12-30 in every save, export, form picture and table list at hand: nothing shows a place or a list's words | One Run of a model with some of them set, its Run Report; the lists' words read off the forms |
| SAP2000: Area Design Requests; a frame's lateral bracing of another design than steel. (A steel frame's bracing is in the .sdb since 2026-12-30, byte for byte as SAP2000 26.3 saved it: model K1. SAP2000 26.3 opened a file with bracing the Engine wrote and showed both rows as written, 2026-12-31: KB. A distance typed as an absolute one goes in as its part of the length, and a brace of both flanges as one of each) | The requests' list is seen in model K1 (`ConcreteShellACI/DesignRequests`), with one request only: what its numbers mean needs a second save. The other bracing's place is not known. They are entered by the tables' own fields (Design > Design Tables), kept in `<file>.sdb.not-proven.json`, shown again on opening and put into SAP2000's tables at the Engine's Run, each row read back. SAP2000 26.3 took a row in each through its tables and gave it back as sent, distances by the word RelDist (2026-12-30; AbsDist not tried). SAP2000's own menu words for them are not known | A brace given by its absolute distance and one of both flanges, saved |
| SAP2000: Steel Frame Design Lateral Displacement Targets and Time Period Targets | Kept beside the file only. A displacement target sent through SAP2000 26.3's own table gave "System memory preserve error for OptimizationD!" and damaged the open model (PC check, 2026-12-30), so neither table is ever sent, by the Run, the chat or the .s2k; the Run Report names them to type in SAP2000's own form | One save with a target typed in SAP2000's own form, which would show its place in the .sdb |
| SAP2000: steel Za, ZsProgDet and Zs (Eurocode 3 2022, Italian NTC 2008 and 2018; SAP2000 has shown them for Eurocode 3 2005), FictShear (Chinese 2018; shown for 2010), ElemType (Chinese 2018), concrete BracedMajor and BracedMinor (Eurocode 2 2023, NTC 2008; shown for Eurocode 2 2004), cold formed Eurocode 3 PDelta | The one free place that fits in all 19,696 records of SAP2000's saves, in ETABS's order of the same record and with the value SAP2000 shows (the seed's last `near` lines say which for each). The Engine's Run lays every inferred setting beside what SAP2000 reads, sends an overwrite again if it differs and names a preference | Each one changed in SAP2000, saved |
| A SAP2000 frame's design overwrites: 2,605 of 2,682 have a place in the file. Proven for the same codes: every one the save's note does not name. Those it names are at a sister edition's or ETABS 23.2's place | The same saves: the Engine writes every steel and aluminum record and three codes' cold formed ones the same as SAP2000, byte for byte; the concrete ones but for the torsion cover, which SAP2000 works out from the section, and Eurocode 3's cold formed but for two such numbers. The frame types between the shown ones are ETABS 23.2's for the same code | Each `near` line's item changed in SAP2000, saved |
| The first steel design overwrite of a SAP2000 model that had none: every steel frame gets a record | The same as concrete, which SAP2000 opened without a message in all 30 files (DOPN, 2026-12-24); SAP2000's own files have a record for every steel frame | One of our files with a first steel overwrite opened in SAP2000 (they wait on the PC) |
| A constraint deleted while an auto wind load names it beside others or one after it, or an eccentricity override or user seismic load names it | DGB and DGD (Q8): a diaphragm alone in its winds, the same as SAP2000's save; the joints' entries, whose places move down (C16, C17) | A model of three diaphragms with joints and an auto wind load, the second one deleted |
| One of several user hinges on a frame moved, changed or taken off | C2g's frames with two and three hinges: all the frame's hinges are written again as newly assigned | C2g with B3's first hinge deleted and its second moved |
| A cable modelled by straight frame objects and given by its tension or sag | F3's CB-FRM (undeformed length); the typed value is kept in its own place | CB-FRM with a horizontal tension typed |

SAP2000 26.3 takes only a linear static case as a hyperstatic case's base: its own SetBaseCase refused the nonlinear static NL1
(C1m), so the Engine refuses it too, with that reason. Interpolated damping, soil interaction and a time step adjustment in a
history in the frequency domain are refused by name: no save shows where the file keeps them.

Proven on 2026-12-23 by SAP2000 26.3 opening 49 files the Engine wrote and saving them again (NP4, one kind a file). 37 came back with
the same records. In ten SAP2000 only filled in or put in order what is its own: an axis of a new system that has no grid line gets one
at 0 without a name, and the system its plan lines; a steady state case solved directly gets the first modal case; HL-93K becomes a
general vehicle; a lane's Discretize by span, which the Engine gives a new lane as SAP2000's import does, is turned off; a reference
line's elevation goes before the grid lines'. Two were wrong and are put right: a combination inside a combination inside a third
(A07), and HL-93S, which is for every response (A01). So these are off the list: a distributed load taken off a frame, a vehicle class
and a cable deleted, a gravity load in any pattern, a combination made SRSS, given frequencies in a steady state case, new constraints
of the eight kinds and in another system, a diaphragm's axis changed, a reference line changed, hidden or in another system, a
Cartesian system moved and turned. A number SAP2000 only keeps (a vehicle's loads, a section's torsion constant) is not proven by this.

A reference line in another system (C14) was the one file SAP2000 did not open. Its elevation named a second line where there was one, and
the new system had no plan lines. Both are now written as SAP2000's own (DD2), and SAP2000 opened the new file, with A07 and A01 written
again, and kept every record. In a system SAP2000 has not opened and that has no X, no Y or no Z line, or is cylindrical, the line is
refused by name.

## SAP2000's concrete rebar and steel joists (.SDB)

Proven on 2026-12-23 by SAP2000 26.3's own saves (DC, DC2, DJ, P1), byte for byte: a column's bars along the sides or in a circle,
with ties or a spiral, on a rectangle, a circle and a trapezoid; a beam's covers and four areas on a rectangle,
a circle and a trapezoid; the two joist types. J1, J1b and J2 give
the same values for a joist changed, one deleted and that circle and trapezoid; a changed joist differs only in what SAP2000 leaves behind or works out itself
(the old capacity rows, unused spans, the weight over the density).
SAP2000 itself refuses a column's rebar on a tube, a pipe and a tee, and bars along the sides of a round column; it gives bars along the
sides ties when a spiral is asked, and reads any joist type but Standard and Envelope as Envelope. The Engine does the same.

| What | Built from | What a save would show |
| --- | --- | --- |
| A steel joist in a file with no steel section | SAP2000's own I record (P19c) as the start instead of the file's | A joist made in a file with concrete sections only |

## SAP2000's small area and frame assigns (.SDB)

Proven on 2026-12-23 by SAP2000 26.3's own saves (Q1h to Q1o, Q3e, Q3f), byte for byte: an area's added mass, material temperature, thickness and
joint offsets corner by corner, automatic mesh by number or by size, edge constraint and creep rebar ratio; a frame's material temperature and
creep rebar ratio.

| What | Built from | What a save would show |
| --- | --- | --- |
| An area meshed by points on edges, cookie cut lines, cookie cut points or general divide | The mesh record of Q1m2, its unused fields taken in the API's order | One area of each type, with a group other than ALL, a rotation and a general size |
| Thickness or joint offsets by joint pattern | The 12 bytes after the "by object" word of Q1j and Q1k: pattern, then factor | One area of each by pattern Default times 0.3 |

## SAP2000 values set through another one (.SDB)

Some values SAP2000's forms have no box for, or only beside a choice. The Engine sets them the way SAP2000's user does and the save says what
else changed (Ahmed 2026-12-24). Every route was read back from the file on P01; SAP2000 has not opened these yet:

| Asked for | What the save does | Proof wanted |
| --- | --- | --- |
| A load case started from a linear static case | A nonlinear static copy of that case (its name with -NL), with the same loads, and the start from it | SAP2000 opens it, both cases as given |
| Another kind of hardening, or station spacing by the other rule, with no number given | The choice, with the number the file has for it | The choice and the number in SAP2000's export |
| A section cut's axis vector | The axis given by a vector too | The cut's axes in SAP2000's export |
| The rebar diagram's negative fill colour | The positive one, which the file has for both | None: SAP2000 has one colour |
| A vehicle's own class given a factor other than 1 | A second class of that vehicle (its name with -1), as SAP2000 made of the Engine's file, with the moving load cases on it | Both classes and the cases in SAP2000's export |
| A shell section's material angle | The field a plane or asolid section keeps its angle in: SAP2000 exported 0 for the one tried before | The angle in SAP2000's export |
| An X grid line's bubble at the start | Both fields SAP2000's own save has (sap-vars v131), not one | The end in SAP2000's export |
| A joint made special, or ordinary again | The flag SAP2000's export is read from | SAP2000's export of the joint |
| A lane's discretization by span typed | Its choice "Yes" too; SAP2000 turned the span choice off again when it opened the file (NP7), as it does with a lane of its own | None: SAP2000 decides |
| TCVN 9386 vertical: AvgOverAg, Tb, Tc and LBFact | Written as typed; SAP2000 put its own back when it opened the file (NP6) | None: SAP2000 works them out |

A shear modulus typed gives Poisson's ratio, the Von Mises yield stress the material's own strength, and a load's distance along the frame its
relative distance: values proven on their own.

## SAP2000 26.3's own file (.SDB): frame sections

Compared with 13 fillet sections of SAP2000's save DA (2026-12-23), its trapezoid DC-Z1, 14 of P22g, and its API's 40 fillet sections and 40 trapezoids.
Area, inertias, moduli, radii, and an I's torsion and warping constants are SAP2000's own on all of them.

| What | Built from | What a save would show |
| --- | --- | --- |
| Section Designer: what a drawn section is designed as (steel, concrete or none); shapes of different materials together; the torsion constant of several shapes that do not touch; a turned shape other than a rectangle or an I | Every shape and arrangement of bars of SDS1 to SDS3 (25 sections, 2026-12-24): each drawn again gives SAP2000's own record, its torsion constant within 0.5% (a polygon's, a sector's and a turned I's within 2.5%, as SAP2000 meshes them its own way) | One section of each design type, one with steel in concrete and one with a turned channel, made in Section Designer and saved |
| A trapezoid's torsion constant, on sizes whose mesh cuts a corner off (27 of the 40) | ETABS's mesh rule: SAP2000's own value on the other 13, up to 0.7% off on these | How SAP2000 meshes such a corner |
| A trapezoid's shear areas | Read off the 40 between their proportions: within 0.01%. One width under 0.14 of the other, or a top 2 to 2.4 times the bottom, is past them and the gap is not known | Trapezoids of those proportions |
| A steel I whose fillet ends on one of the 100 lines SAP2000 slices the depth at: its shear area along 2 | ETABS's outline rule, up to 1.2% off on three of P22g; within 0.07% on every other size | Why these differ |
| A steel I with a fillet radius and flanges of two sizes: its shear areas | The same rule, 0.31% and 0.02% off on the one saved (DA-FU) | More such sections |
| A pipe or a tee in a file with no steel section to copy | SAP2000's own I record (P19c) with the shape and sizes set, as its eight tubes in DA came out the same | A pipe and a tee added in SAP2000 to a file with concrete sections only |
| A fillet radius in a model whose length unit is not the metre | SAP2000 draws a chord per 0.01 of arc in metres | One made in a model in mm or inches |

## SAP2000 26.3's cold formed sections (.SDB)

The eight shapes (C, Z, L, Hat, Box, Pipe, I and T) are written with SAP2000's own values: all 64 sections it made and saved on
2026-12-23 (DA: lips at 50 to 90 degrees, angles without lips, two flange widths) come out to 11 digits, but for this:

| What | Built from | What a save would show |
| --- | --- | --- |
| A Cold Formed Z whose lips are not at 90 degrees: its warping constant | The middle line's own, which is SAP2000's at 90 degrees; on DA's five sloped ones it is up to 0.4% off, by a rule not found | More Z sections with sloped lips, for the rule |
| A Cold Formed C or Hat with Include Shear Center Offset in Analysis unticked | A steel channel's tick (P5), the same field of the same record | One of each unticked |

### Load patterns, kept in the .SDB (run on Model-B, 2026-12-23)

| What | Built from | What a save would show |
| --- | --- | --- |
| Reducible Live, Snow, Temperature, Roof Live and Notional load patterns | A Live or Other pattern of the file, with the API's number for the type (4, 7, 10, 11, 12), which every type a save did show keeps | One pattern of each with its load case: the case's design type and action |
| A design code changed: AISC 360-10 and 360-16, ACI 318-14 and 318-19, AISI-ASD96 and AISI-16 | Model-B's and P01's own preference records, which differ in a few bytes only | One file before and after its steel, concrete and cold formed codes are changed |
| A new steel's strain hardening and acceptance strains | The steel record of a changed material | A new steel with values other than SAP2000's defaults |
| The number of modes of the model's own modal case changed | The modal case's own record | MODAL saved with another Max Number of Modes |

### Definitions SAP2000 has and no save used until 2026-12-31

SAP2000 26.3 saved nearly all of them on Ahmed's PC on 2026-12-31 (files MD, UG and MD2), and the Engine reads every one of those files as SAP2000
exports it. They are now in the .SDB itself, at SAP2000's own places. SAP2000 26.3 opened four files the Engine wrote with them into two
real models and saved each again (2026-12-31, `one-check/results/WD`, project files): every table the Engine reads is the same after SAP2000's save, and where SAP2000's
export lists a value it is the one the Engine wrote. Two of them were not in those files, so SAP2000 has not opened one the Engine wrote: Modify Undeformed Geometry and
the plot function sets. They are: time dependence of a concrete by code, its three effects, factors and creep
terms; a tendon's relaxation; soil materials; reference line curves in plan and in elevation; fireproofing; a frame's nonprismatic parameters (kept in the file; the export did not list them for a frame of a plain section) and
nonprismatic sections; the Virtual Work, Database Tables, Plot Function and Response Spectrum named sets; and
Analyze > Modify Undeformed Geometry, with a target or a mode. A mode's shape is scaled by the largest displacement of any joint in the direction chosen,
the Resultant one too (0.123 asked, 0.03898773 the largest: every joint moved 3.1548 times its own).

**In the .SDB, at a place known by its default, its unit or the order of a list, not by a save** (the save's note says "not proven"):

| What | What would show it |
| --- | --- |
| The values of CEB-FIP 2010, a lightweight density, GL2000's last two values | One concrete of each with those values changed, saved by SAP2000. Its tables did not take them |
| A Highway Curve in plan is drawn as an arc at the corner; how many points a Circular Curve in elevation is drawn with; a Highway Curve in elevation given a radius | The line drawn in SAP2000, beside the Engine's: SAP2000 kept the Engine's points as they were when it saved the file again |
| A joint's target position set by hand before the geometry is changed; a stage or step number of the target's case | One joint with a target set in the form: SAP2000 kept the Engine's in the file, but its export does not show it |

**Still beside the file** (`<name>.sdb.not-proven.json`): the number SAP2000 gives to the word is not known, and a wrong number once closed SAP2000. The
Engine's Run puts these in through SAP2000's own tables before the analysis and reads them back. Opening the .SDB in SAP2000 by hand does not show them. A
material with one of them keeps all its other values in the file:

| What | The save that shows it |
| --- | --- |
| Cement type other than GL2000 Type II and NZS 3101 42.5N, every cement type of CEB-FIP 2010 and that code's own number; ACI 209R-92 steam curing; an AS 3600 environment other than Temperate Inland; a tendon by ACI 209R-92 | `more-definitions-2/words` w04 to w37 (project files), one word a file. A word SAP2000 does not know stops that window taking any table until it is restarted, as it did at w04 (Eurocode 2-2023), so each unknown word needs a fresh window |
| That a concrete is by Eurocode 2-2023: SAP2000's file has one number for both editions, and its export gives both tables | None: SAP2000 itself does not keep it |
| A Plot Function set against Frequency or Step, or Phased; a Database Tables set with PSD At PSD | One of each made in SAP2000 (a steady state and a PSD case in the model) |
| The Pushover named set | SAP2000 refused the row for a nonlinear static case not run yet: one after a pushover analysis |
| Bezier Child and BSpline Child points of a reference line | One line with a child point |

The form of **Analyze > Modify Undeformed Geometry** is laid out as SAP2000 26.3's (pictures of 2026-12-31), with its directions and its selected joints only.
No save has the change made for some joints or for two of the three directions: the joints left out keep their own place in the file, and the directions are
SAP2000's three on/off values. It moves the joints in the .SDB itself, by the displacements the program worked out. The Run therefore analyses the moved
joints and need not put the targets in; SAP2000 asks that its target fields not be set in its tables, so the Run does not, and says so.

An HL-93K, HL-93M or HL-93S with a dynamic allowance is written as a general vehicle: axle loads up by the allowance, the lane load as it is, as SAP2000's field
list says. One HL-93K at 33% would show SAP2000's own.

## SAFE forms built without a picture or a save

Ahmed 2026-12-23: the last 15 of SAFE 20.1's 127 forms are built from the best evidence, so OK works in every one, and are
**not checked against a picture of what they make**. They are not counted as identical (112 of 127 are). The evidence is
Ehab's pictures of the forms themselves, ETABS's form and table of the same thing, SAFE's own table fields, and CSI's public
SAFE help (docs.csiamerica.com, Slab Property Data, Quick Tendon Layout, Structural Geometry).

| Form | What the Engine does on OK | What is not known |
| --- | --- | --- |
| New Model: Flat Slab | The floor on the Model Datum story, columns below and above | Where SAFE puts the floor, drop panels and columns |
| New Model: Flat Slab, Add P/T (P/T Data ...) | Tendons in Layer A along X and Layer B along Y, banded over the grid lines or distributed, high over the inner grid lines and at mid depth at the edges; strands from the self load balancing ratio within the precompression limits | Its form was never pictured, nor SAFE's strand rule, its defaults, its list of Tendon Property (Tendon1 here) and the words of the two CGS boxes, which CSI's help page does not have. "Add Partial Tendons if Needed" is greyed |
| New Model: Flat Slab with Perimeter Beams, Waffle Slab, Two Way or Ribbed Slab, Steel Deck | As the Flat Slab | The same |
| New Model: Single Footing, Combined Footing | One slab the edge distances about its load or loads, the first at the first grid crossing; an area spring with the Subgrade Modulus; the point loads with their size | Where SAFE puts the footing on the grid |
| New Model: Base Mat | A slab a bay to the edge distances outside the outer grid lines, one area spring, the typical loads at every crossing | The same; one slab or one a bay |
| Drop Panel and Column Capital Dimensions | Kept as ETABS 23.2's fields Column Drop Panel?, Automatic Drop Panel Column 2-Axis and 3-Axis, Column Drop Panel Slab Property, and Column Capital 2-Axis, 3-Axis and Height | The capital's field names in the .f2k |
| Beam Design Property and Rebar Data | Bar materials and covers go into the section's rebar; the flange is kept as Flange Dimension Option, Flange Width, Slab Depth | The words of the second and third flange option in the .f2k; the shape number of a concrete L in the .FDB |
| Beam Design Overwrites | Kept as Concrete Slab Design Overwrites - Beam Based; with several beams it opens with the first one's and OK gives them all the same | The table's name and fields in the .f2k; what SAFE shows for beams that differ |
| Floor Cracking Analysis Parameters | Kept as fields of the nonlinear static case | The fields' names |
| Slab Property Data, Orthotropic | Effective thickness in local 1, local 2 and for twist, kept with the slab's row | The three labels as SAFE shows them, the fields |
| Load Case Data: mass source, design load type, load application, results saved, nonlinear parameters other than the defaults | Refused at OK by name, nothing changed | Their places in a SAFE case's record |
| Advanced Modeling Options | Kept as SAFE's own table Analysis Modeling Options | 2D Plate's place in the .FDB |
| Line Spring Property Data | Vertical is local 2 and Rotational is about local 1, both written into the .FDB | Which local axis SAFE calls Vertical |
| Frame and Shell Load Assignment - Temperature | A different top and bottom is their average with the gradient (top - bottom) / depth; Add to Existing sums into one load | The gradient's sign and record; one record or two after Add to Existing |

What the .FDB has no known record for (floor cracking in SAFE 22.7's file, a concrete L's design flange) stays with the Engine: in the .f2k, and in a file beside the .FDB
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

Not proven, and said so beside the design results and in the run's notes:

| What | What is known | What would show it |
| --- | --- | --- |
| Steel connections | ETABS 23.2's own list of 1,466 tables has none for a connection design, so there is nothing to read; a table brought in from an export is shown | A version of ETABS that lists one |
| Any design of a large model (over 1,000 frames and areas) | The same reading as the small model's | The large copy with its designs, compared the same way |

SAFE's slab, strip, punching and beam design results are read from SAFE's own design tables in the same way, and all say "not proven":
no designed SAFE file was seen yet. The Engine asks for the slab and punching tables even where SAFE lists them as empty, as ETABS
does with punching. What would show it: SAFE's own flat slab and
post-tensioned examples designed by `scripts/check-safe-results.ps1`, which exports every design table ([SAFE-ONE-CHECK.md](SAFE-ONE-CHECK.md)).

SAFE designs a slab by strips or by finite elements. The second gives contours on the slab; ETABS's list of tables has none of
them, and SAFE's own list after a design was not seen, so the Engine shows the strips, beams and punching only.

## SAP2000's design results in the Engine

Read from SAP2000's own design tables; none is worked out here. An Engine Run in SAP2000 26.3 with every design started gave 54,090 values,
0 different from SAP2000's (2026-12-24): concrete columns, steel, aluminum and cold formed frames. Not proven, and said so beside the results,
as that model had none of them: concrete beams and joints, crack widths, concrete shells with reinforcement (SAP2000 answered only
"Reinforcement is not found"), and steel continuity and doubler plates, beam/column ratios, brace forces and deflection checks. They are shown by
SAP2000's own fields, tried on made-up rows. That CBMajRatio is the columns' capacity over the beams' is read from its name.
What would show it: one Run of a small model with each of them, and one with the Eurocode codes, whose tables have other fields.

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
One that differs sends the whole call back to SAFE. Spectra and nonlinear cases (uplift, cracking, long term) are read from SAFE. A load case that gives
nothing but zeros in a call proves nothing of the others, so another is taken; a call that has only zeros in the first three is read from SAFE.

**Built from the nearest evidence, not seen in any SAFE file with these kinds in it** (Ahmed 2026-12-30: "build literally everything so that we
check once"):

| Kind | What it is built on | Until it is shown |
| --- | --- | --- |
| SAFE: end releases, partial fixity and rigid end zones of a beam or column, point loads and point moments on one | Proven in ETABS 23.2 and SAP2000 26.3 (PC check of 2026-12-30: ten portals, each beam with another kind of end, a load case for each kind of load, every row the program's own). SAFE writes the same kind of record | SAFE's request: its load cases are set against the program first; an element that differs is read from the program |
| Line springs | Expected as the area springs of `soil`: made joints under the slab with springs, so nothing new in the frame's or shell's record | A record not known has every load case checked, SAFE 20.1 too |
| Drop panels, stiff areas | Plain plates of another thickness | The same |
| Ribbed and waffle slabs, nonprismatic and layered sections, stiffness offsets | Not worked out | Read from SAFE, and named |
| Prestress | Tendons load the joints, so the slab's forces come from its displacements as for any load. What SAFE adds to a tendon's own elements is not known | The case is checked as the others are |
| SAFE's five load tables of a larger Run (joint force, area uniform, area and frame temperature, frame distributed) | The same as SAFE 20.1's own rows on the three models, value by value. The names SAFE's API gives their columns are known for the joint force only (SAFE 23.1) | Made only when the model's units are the ones shown; the others are read from SAFE |
| A large model | Forces of 60,000 thick shells in 0.2 s a load case, 60,000 frames in under 0.1 s, on made-up elements; how long SAFE itself takes to give them is not known | |

**What would prove all of it, in one visit:** Help > Run the results check for SAFE, on any PC with SAFE 20 to 23 (`scripts/check-safe-results.ps1`), with the design results in the
same run. What it builds, keeps and sends back, and how each part is checked here, is in [SAFE-ONE-CHECK.md](SAFE-ONE-CHECK.md).

An Engine Run of a larger SAFE model also shows it: `results read trace.txt` beside the run copy says for each call and load case
whether it was the same, and by which element it was not.

## A large ETABS model's results shown right after a Run

Proven on 2026-12-30 and 31 (Ahmed gave the PC for the night) on the large building of 4,787 joints, 1,721 frames, 1,073 areas and 109 load cases, in
ETABS 23.2: the joints', frames' and shells' results of every kind of load case it has, each held against ETABS's row by row; every call's modes for
60 elements spread over the model; a linear and an envelope combination of each, of the base reactions and of the story forces; the periods and masses;
after a design of its shear walls too, `Joint Drifts` made from the joint results (1,186 rows of Dead, a wind case of several steps, and a linear and an
envelope combination, each with and without such a case); and its concrete design, 2,651,005 values in 11 tables. A small model's modes have the joists' forces too, read from ETABS
at the end of the Run. On a large SAP2000 model 191 calls of load cases were the same. The first results were
on the model 230 seconds after the analysis ended, before the designs. What is left:

| What | What is known | What would prove it |
| --- | --- | --- |
| `Joint Design Reactions` of a model with area springs | It holds the supports on the area springs, which the joint results do not, so it is read from ETABS: in the 3 minutes it may take, 100 of the large model's 109 load cases; the Run names the others | Nothing to prove: open those in ETABS |
| Combinations of `Joint Drifts` and `Joint Design Reactions` with Absolute, SRSS and Range | Made since 2026-12-30, checked only against made-up numbers. Linear Add and Envelope are ETABS's, also with a load case of several steps | A Run of a model with such combinations: it holds one of each kind against ETABS's |
| The first results shown before the program's own (`EarlyResults.cs`): once the program has answered its analysis, while it designs. Not sooner: on one Run of the large model, read from the moment the .LOG said complete, ETABS was still writing its `.Y` files, answered 1 and held no results (whether our reading was the cause is not proven) | Every table of them is the same as ETABS's on ten small models (one saved by ETABS 20.1, one by 22) and as SAP2000's on six. The Run after that one, with the early reading, had no such error | A few more Runs of large models |
| Base Reactions, Story Drifts and Story Max Over Avg Drifts among them (`EarlyTables.cs`) on a model whose base is not at 0, or with leaning braces | Corrected on 2026-12-31 from the large building's files: the moments are about the base's level, and the joints of a story's drift are the tops of its columns, braces and walls. The 208 rows of both story tables for Dead and twelve modes then agree with ETABS's | A Run of the large model with that version |
| The wall design tables of a large model, designed from ETABS's menu | On 2026-12-31 the walls were designed and the Run went on to its end, but ETABS listed `Shear Wall Pier Design Summary` as empty just after the design, so its 704 rows were not in the results. The list is asked for once more now when all else is read | A Run of a large model with that version |
| Sum tables of a large model read on after the time limit, with their combinations | On 2026-12-31 `Pier Forces` came without combinations, `Diaphragm Forces` with 56 of 111 load cases and `Integrated Wall Reactions` with 31. They are read on now; a table holds at most 500,000 rows of combinations, and the Run names those left out. That a wall bay's reactions of a linear combination are the sum of its load cases was worked out from ETABS's own rows of a small model; of an envelope it is not known | The same Run: it holds a combination of each kind against ETABS's |
| A copy with a finished analysis opened a second time when ETABS ends while opening it (2026-12-31) | ETABS ended once so, and the analysis of 35 minutes was removed with the copy | It happening again: the run window says "tried once more" |
| SAP2000 that answers no table any more is said at the end of the Run (2026-12-31) | Three Runs in a SAP2000 window that had failed a text import: every table was listed as empty, and the Run said that everything came back | The same line shown by such a Run |
| A shell result of a mode after the first few (8 of 30 on the large model), given when it is picked | The same rows as in the whole, on m5 and s5 | A look at one of them after a Run |
| A minimised ETABS window kept up while a file opens | A file opened in a minimised ETABS gave error miOpen and half a model | A Run started with the window minimised |

## Spectra and time functions by code (ETABS)

ETABS 23.2's own saves FN1 to FN4 (2026-12-23) hold 471 functions of every table it has, and the Engine writes each of them the same
byte for byte (`EdbFunctionCodesTests`). What they do not show:

| What | Written from | What would prove it |
| --- | --- | --- |
| KBC 2016 with Ss under 0.3, and on rock less than 20 m down for SC, SD and SE: Fa and Fv | ETABS's F219 to F226 and SAP2000's function for SC. ETABS gives the curve of the Fa and Fv the Engine writes (EF2, 2026-12-24); which ones it would work out itself is not known | One of each made in ETABS's own form |
| SNiP KR 20-02:2018: Tc of soil I, and agv/ag of a vertical spectrum between 0.4 g and 1 g (0.9 taken) | ETABS's soils II and III (F355 to F359, G367); agv 0.8 ag at 0.4 g and 0.9 ag at 1 g (G365, G368) | A function of soil I; a vertical one with ag 0.6 |
| Site class ZF of TSC-2018 | The list's order; such a function is kept as points anyway | A function of ETABS's own form |
| Eurocode 8-2004, vertical, in SAP2000: the form keeps to the code's 2.5/q; ETABS has 3.0/q, which its form here now shows | EN 1998-1, 3.2.2.5 (5) | The curve of a vertical function in SAP2000's own form |

These stay User Defined points of the same curve, and the save says so, because no save shows how ETABS keeps them: a site by latitude and
longitude, zip code or island; a site class F without its own coefficients; ASCE 7-22's vertical spectrum; Eurocode 8 for other countries than CEN Default,
but for ground B of Norway and Portugal and Singapore's three grounds; the Italian 3274's SLD levels; KDS's zone User; Mexico CFE-2008 with I 0.9 or
0.7; Peru 2014's A1 and A2; SNiP's soil I; TSC-2018; Venezuela's factors 0.65 and 0.85. A function of each made in ETABS's own form
would show it.

ETABS also opened the 48 functions the Engine wrote at places no save had shown (EF2.EDB, 2026-12-24): it read every choice as it was written.
ETABS opened 395 functions the Engine wrote (EF1.EDB, 2026-12-23) with the values given and the Engine's curve, but for these, which stay
User Defined points now because ETABS's own curve is another: Peru E.030's irregular structure (ETABS takes a quarter off R again at each
opening: 7 became 5.25, and its save held 3.94), NBCC 2015 (its save puts Sa(5.0) where F(5.0) is, so 5 s is wrong when the file is opened
again), SNiP's vertical spectrum (it does not follow ag), a country's own Eurocode 8 values (it has its own), SP 14 at seismicity 9 with soil
III or IV (it gives nought, and the form gives no spectrum), and TSC-2018, which has no curve without R, D and I. The first two are ETABS's own saves of functions made by its own tables too.

ETABS leaves 18 of these tables out of its own .e2k (NBCC, the Italian codes, KBC, KDS, Mexico, NEHRP 97, NZS 1170). One of those made in the
Engine goes into an exported .e2k as User Defined points. One read from an .EDB has no points there, and an .e2k does not carry it, as with ETABS's own export.

## The right-click Information forms (2026-12-26)

ETABS's and SAP2000's Information forms are built from pictures of each (ETABS Ultimate 23.2 and SAP2000 26.3, 2026-12-26 and 2026-12-30). What no picture or save shows:

| What | Written from | What would prove it |
| --- | --- | --- |
| SAFE's Information forms: the order and words of their rows | ETABS 23.2's help pages of the same forms, and the look of ETABS's | A picture of each form's tabs |
| An opening's Design tab: not made; a wall's Wall Curve Type is shown, not changed | | A picture of the tab |
| A frame's Design Overwrites and the overwrites forms: End I and End J of an automatic end offset (blank here), a composite beam's deck and floor sizes (blank), "Program Determined" of Beam Fu, Plate Fy and of every pier and spandrel item, whose program's own value is not read from the .EDB | The items' own words | Pictures of each on a designed model, with its .EDB |
| A composite beam's Consider Axial Force and Magnify Moments, Lx, Ly and Lz: shown, not changed, as ETABS's table has no column for them | | A save with each changed |
| Rows of a bracing or vibration choice other than the pictured one (Length Specified; criteria other than Walking) | The table's columns | A picture of each choice |
| A support line's layer other than Layer A: the two last numbers of its record are 1 in every save, so another value is left blank | | A save with a line on Layer B |
| Slab rebar counted by spacing: the words "Maximum Bar Spacing" | ETABS's table (Max Spacing) | A picture of one |
| A strain gauge, slab panel, support line or slab rebar given another unique name: made again under it, with a GUID of its own | | |
| A link's unique name: shown, not changed | | |
| Slab Information: the rows under Property Modifiers, Joint Offsets, Thickness Overwrites, Floor Meshing Options, Edge Releases and Groups, and the words of a value other than the default | The items of the Assign forms | Pictures with each one open, and with a value given |
| The "..." button that opens an item's own Assign form | The program's property lists elsewhere | A picture of such a row picked |
| ETABS Link Properties on a frame: left out, as the Engine does not hold a link property on a frame | | A save with one |
| SAP2000's Information: an item with a value given lists the columns of SAP2000's own table under it; the pictures show "None" there | The tables | A picture of a frame, an area and a joint with springs, masses, releases and a mesh |
| SAP2000's Information while the model is not locked: a double click on a row opens its Assign form, and OK stays grey | The pictures are of a locked model | A picture on an unlocked one |
| SAP2000's Information of a link, a cable and a solid, laid out as pictured on 2026-12-31: a one joint link, the loads of each, what Assign Load... opens (the Engine lists the Assign menu's load forms) | SAP2000 26.3's pictures show each with no loads. The GUID is empty where the file read has none for the object; a coordinate is changed with Edit > Move, not in the form; a cable's and a link's label is not changed here | A picture of each with a load, and of Assign Load... open |
| A unique name typed over, in the .EDB | The "Name" of the object's own record | A save with one typed over |
| A joint made special, or no longer, in the .EDB | Field 15 of the joint's record, as ETABS writes it for a joint drawn on its own | A save with it changed |

## Forms pressed one by one (2026-12-30)

Every form of the three programs was opened, filled and saved on real models. These are written where nothing showed the place, or a
value no save holds:

| What | Written from | What would prove it |
| --- | --- | --- |
| Frame Self Weight Option (Full Length, Clear Length) of End Length Offsets, ETABS and SAFE | The four bytes after the rigid zone factor, 0 in every file we have, all of them Auto | A save with one frame of each |
| End length offsets on a column or brace (ETABS) | A beam's own | A save with a column's |
| Named releases other than M3 at end J, named releases with springs, changed or deleted named sets and walking vibrations, their Dining and Rhythmic thresholds | The one of each that was saved | One of each |
| Table named sets: changed, deleted, and their step options | An added one | A save with one changed |
| ETABS and SAFE: a line or area spring's nonlinear options, colour and notes | A point spring's | A save with each |
| SAFE: bar sizes of quick cracking, least compression ratio | ETABS 23.2's file with 16 and 20 | A SAFE save with other sizes |
| SAFE: grid systems, reference points, uniform load sets, dimension lines, the order of load cases | ETABS's records | One of each |
| A frame the open structure wind does not load | The record's first number, 1 on a loaded frame | A save with one |
| A linear link with no direction active | A link with some | A save with one |
| A function deleted from before the end of the list | The place numbers of the ones after it, moved down in the load cases | Open such a save and look at the time history cases |
| SAP2000: Moving Load Case Results Saved, correspondence ticks | Its own table | A save with each ticked |
| The notes and automatic combinations of a shell design request, greyed | SAP2000 26.3's pictures of 2026-12-31 show the menus and the forms these open from, which are laid out as pictured | A request with notes |
| SAP2000's Pushover Parameter Sets (forms as pictured on 2026-12-31): the words its tables keep for the radio buttons (DemandFrom, PlotAxes, StructType), the PlotType word of the axis data and of the soil-structure interaction, the titles of the lists but for Force vs Displacement, and the small forms of Modify/Show... and Modify/Show SSI... | The fields are SAP2000's own field list; the words are those of the form; the small forms show the table's field names | A file saved with one set of each kind, a user one among them, and a picture of the small forms |
| SAP2000's Virtual Work Diagram > Show Named Set..., and the Foundation Assembly Operations form of a model with an assembly: Modify/Show... opens the rows of SAP2000's two tables, Unlink and Delete take the assembly's definition off and leave its objects, Update is left to SAP2000 | The pictures of 2026-12-31 show both forms with nothing in them | A picture of each with one item |
| SAP2000's analysis options: a separate process, the number of parallel cores, memory-mapped files No, the hinges' damping other than Tangent Stiffness and its mixed fraction | The same record in ETABS 23.2's file, whose other fields stand in the same order; the rest is proven by SAP2000's own saves (sap-vars v001 to v013) | A save with each set, or the Engine's file opened in SAP2000 and its form looked at |
| SAP2000: Automatically Generate Code-Based Design Load Combinations changed in a file that has no such options for that design | The options of the design another file has | A save with the tick off |
| SAP2000's named sets of load cases to run | None of its tables has them, so the Engine keeps its own on this PC | A save with one set |
| SAP2000: ACI 350-20's concrete shell overwrites (covers, layers, exposure, Sd factors) put in at the Engine's Run | SAP2000's own field list of the table (the area's name goes in AreaName) | SAP2000 26.3 took none of them and gave no message (K1, 2026-12-31: two covers); the Run Report names each one left out. A row in a new SAP2000 window, and one save with such an overwrite set in SAP2000's own form: `sap-design/last/KB.cs`, which could not try it because its window had opened a text file |
| SAP2000's design combinations, groups, bracing and targets picked in the Engine | SAP2000's own tables. Targets have no known place in the .SDB: they are kept beside it | One Run with each |
| ETABS: group All as a steel or concrete design group | The record of another group (GP10a) | A save with All picked |
| ETABS: General frame sections made or changed by the Engine | SAFE's General section and ETABS's section records | One opened in ETABS, its properties beside the form's |
| ETABS: a Section Designer section deleted, drawn anew, or a section of another kind made drawn | The records ETABS leaves when it has none | Each opened in ETABS |

Not in the program's own file:

| What | Where it goes |
| --- | --- |
| Draw > Working Planes (ETABS) | Beside the .EDB (`.EDB.panels.json`), said at the save |
| ETABS isolated column footings and soil profiles | No place known: the save says so by name |
| SAP2000 frame fireproofing | No place known: the save says so by name |
| ETABS section shapes no save shows (castellated and cellular beams, cover plated, built-up and hybrid sections, joists, braces with restrained buckling, cold formed, precast and encased shapes, composite walls: 20 in all) | In the .EDB as a Section Designer section of the same parts or a General section of the same properties, so the analysis is right. The form's own sizes are lines of File > Comments and Log; the Engine shows the shape again from them, and its Run puts the shape itself in through ETABS's own table. Tried in ETABS 23.2 on 2026-12-30: 16 of the 17 shapes with a table went in (the .$et shows them), all with one apply in 27 s. The joist was refused for its property modifiers, which its table does not have; it goes in without them now, not tried yet. ETABS has no table for a custom steel joist and a composite shear wall: those stay as they are in the file. A composite wall's EA and EI factors and a restrained brace's weight are not in the stand-in |

## SAFE's forms beside its pictures (2026-12-30)

Every SAFE menu and form was laid beside Ehab's pictures of SAFE 20.1. These were added, or changed, with no picture or save that
shows them:

| What | Written from | What would prove it |
| --- | --- | --- |
| The words of SAFE's File menu, Edit > Add/Edit Tendons, Assign > Tendon and Tendon Loads, and the submenus of Design > Concrete Slab Design | The forms' own titles and ETABS's menus | A picture of each menu open |
| A strip's user covers, and a slab's finite element based overwrites (covers, reduction factor, ignore PT) | ETABS's records and table fields | A save with one of each |
| A tendon section's notes, colour and new name | The other sections' records | A save with one changed |
| A hyperstatic case on Statically Determinant Restraints, and its user points | The Springs case; the points are beside the .FDB | A save with each Restraint Type |
| A concrete L or tee, a channel, a Ritz case drawn new | ETABS's records | A save with one of each |
| "Increase Flexural Rebar For Enhanced Concrete Shear Capacity?" is Yes in a new model | The picture of ACI 318-19 | A new model's preferences |
| Modify/Show Options of the result tables in Choose Tables | Not built: the button says so | A picture of the form |

## Many definitions renamed or deleted at once (2026-12-30)

Engine Commands > Rename Many and Delete Unused Sections and Materials (Ahmed: "add them yes"). Saved and read back on real models of the three
programs with nothing lost; no program has opened one of these files yet. One definition at a time is proven in ETABS 23.2 (RN1 to RN5) and SAP2000 (NP5).

| What | What the Engine goes by | What would prove it |
| --- | --- | --- |
| ETABS: every section, material, pattern, case, combination, group and pier renamed in one save | One renamed (RN1, RN5): the name alone, everything else names it by place | One save of the large model with all of them renamed, opened and run |
| ETABS: a tendon section, a section from a library file and an area spring renamed | The other definitions' records | One of each renamed, opened |
| SAP2000: load combinations, tendon and cable sections and solid properties renamed, and many names of any kind in one save | A frame section and a group renamed (NP5): the name alone | One save with all of them renamed, opened and run |
| SAFE 20.1 and 22.7: many names in one save | One renamed, as above | One save, opened and run |
| Over a hundred unused sections and materials deleted in one save, in each program | One deleted at a time (E1, RN3, RN9, D4): later places come down one | One save of each program, opened and run |

## ETABS's design forms beside the pictures of 2026-12-31

ETABS's gauges, walls, punching, pier sections, results, preferences and detailing forms were laid beside Ahmed's pictures of ETABS 23.2. What
follows is in no picture, save or table:

| What | Written from | What would prove it |
| --- | --- | --- |
| Where a second drawn pier's shapes stand in the .EDB | One drawn pier (CW2) | A save with two piers drawn in the Section Designer |
| A strain gauge's angle: its word in the text and its unit | A frame's angle | A save with a gauge turned |
| Uniform and general reinforcing: what the forms start with in a US model | The metric pictures and ETABS's bar list | The two forms in a model in feet |
| The side of the strip a design diagram is drawn on, and its scale | The strip pictures show the colours only | A picture of a strip's diagram with values |
| Slab reinforcing on the finite elements and crack widths | In no table of ETABS's: the forms say so and draw nothing | A table or an API call that gives them |
| Shell contours when joints are not averaged; design components other than As, Asw, the spacing and Crack Phi | The averaged picture and the table's fields | A picture of each |
| Joists and composite beams told apart in the Design submenus | The section's own shape and name | A model with both, each menu open |
| Drawing Sheet Setup: what Folio, Legal, Tabloid, A3 to A0, ANSI E picked again and ANSI Architectural B to E1 set; whether a Metric (ISO) sheet's sizes are in inches in the file | Letter, A4, ANSI A to D and the title block of Architectural A are as pictured (2026-12-31). The others get the published width and height of the size and leave margins and text as they were; the Engine keeps inches, as for the other types | A picture of the form at each of these sizes, and a file saved with A4 |
| Concrete slab preferences of codes other than ACI 318, BS 8110-97, CSA A23.3-19, Eurocode 2-2004 and AS 3600-2018 (these are as pictured, 2026-12-31): the factors a new model starts with | The factors as SAFE's files hold them for the same code and edition; the four pictured codes agree with those | A picture of each code's Factors tab |
| The CSI Calculator: the key that opens it, its functions, its View and Edit menus | One picture of the form. In Drawing Sheet Setup, Shift+Enter pressed OK and opened nothing (ETABS 23.2, 2026-12-31), so the Engine opens it only in a number cell of the design grids | A picture of each menu open, and the key |
