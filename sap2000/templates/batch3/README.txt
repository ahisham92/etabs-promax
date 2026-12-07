SAP2000 26.3 Underground Concrete captures, batch 3, 2026-12-04 about 16:10-16:25 PC time (Cairo), Ahmed's PC.
Each: File > New Model (kN, m, C), Underground Concrete, one change from the defaults, OK, saved as .sdb,
File > Export > SAP2000 .s2k with the MODEL DEFINITION root unticked and re-ticked (Area Load Assignments
checked on screen). The .sdb of each is included too.

tpl-ugtopslab-hole1         Top Slab, Number of Holes 1, hole row left at its defaults (Rectangular)
tpl-ugtopslab-holecentre    Top Slab, 1 hole moved to the slab centre
tpl-ugtopslab-holebig       Top Slab, 1 larger hole
tpl-ugtopslab-holecircular  Top Slab, 1 hole, Type Circular. The Type list offers only Rectangular and Circular
                            (hole-type-list.jpg)
tpl-ugtopsection-holes      Top Section, 2 holes
tpl-ugtopslab-truck1        Top Slab, Truck Load tab, truck 1 Active = Yes
tpl-ugtopslab-trucks        Top Slab, trucks 1 and 2 Active = Yes
tpl-ugtopsection-trucks     Top Section, trucks 1 and 2 Active = Yes
tpl-ug3sided-haunch         3-Sided Bridge, Haunch Size changed from 0
tpl-ug3sided-openy          3-Sided Bridge, Opening Axis Y (the list offers only X and Y, opening-axis-list.jpg;
                            the other fields did not change when Y was picked, 3sided-openy-form.jpg)

Seen in passing: active trucks add a load pattern TRAFFIC-1 (DesignType Other) written as JOINT LOADS - FORCE;
SAP2000 writes TRAFFIC-1 with the same GUID as COVSOIL in this export.
Exact values for each hole/truck/haunch are in the files themselves; the form values typed are in the .sdb.

Pipes and Plates (2026-12-04 ~16:56 Cairo): File > New Model > Pipes and Plates starts extendedtemplates.exe, a second
window titled "SAP2000 v26.3.0 Plus" with its own File menu. Its File > New Model > Pipes and Plates opens the
"Plates and Pipes Templates" form (pipesplates-form.jpg). Component Category list: Pipes, Tubes, Transitions,
Rectangular Plates, Circular Plates, Connections (pipesplates-category-list.jpg). Pipes types: Straight, Bent Sharply,
Bent Arc, Unequal S Bend, Single U Bend (pipesplates-pipe-type-list.jpg). The form starts with NO component, so
"defaults" here = one Straight pipe with every default kept: Name PipeStraight1, Close Ends No, D 0.3, L 0.6,
thickness 0.01, 24 radial meshes, mesh size along length 0.06 m (pipesplates-straight-pipe-defaults.jpg);
Auto Add Area Sections and Auto Add Constraints ticked (greyed). OK built the model in that second window; saved as
tpl-pipesplates.sdb and exported tpl-pipesplates.s2k (root unticked/re-ticked, every MODEL DEFINITION table).
Other categories/types were only listed, not built.
