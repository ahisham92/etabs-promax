SAP2000 26.3 Underground Concrete template captures, 2026-12-04 (Ahmed's PC). Every default kept, OK, then
File > Export > SAP2000 .s2k with every MODEL DEFINITION table ticked.

Important: SAP2000's Choose Tables dialog does NOT tick the load assignment groups by default even though the
MODEL DEFINITION root box shows ticked ("Joint Load Assignments" and "Area Load Assignments" stay empty).
The first Top Slab export this morning missed its area loads for this reason. These exports were made after
unticking and re-ticking the root, which ticks every child; tpl-ug*-tables.jpg show the tree before OK.
tpl-ugtopslab.s2k is now the redo (with area loads); the first version is replaced.

Files: tpl-ug<type>.s2k, tpl-ug<type>-form.jpg (first tab), tpl-ug<type>-loading.jpg (Loading Data tab),
tpl-ug<type>-tables.jpg. Types: topslab, bottomslab, riser, topsection, bottomsection, 3sided.

Load patterns and load rows found:
- Top Slab: SELF (Dead), TRAFFIC, COVSOIL (Live). AREA LOADS - UNIFORM: TRAFFIC 72, COVSOIL 72.
- Bottom Slab: SELF, TRAFFIC, TOP, COVSOIL. JOINT LOADS - FORCE only: TRAFFIC 36, TOP 36, COVSOIL 36
  (the slab loads are written as joint forces, e.g. Joint=1 TRAFFIC F3=-0.7117, TOP F3=-4.4482, COVSOIL F3=-12.8109).
- Riser: SELF, WATER, LAT_SUBM_SOIL, LATSOIL, LAT_UNI. SURFACE PRESSURE: WATER/LAT_SUBM_SOIL/LATSOIL 144 each;
  UNIFORM: LAT_UNI 144.
- Top Section: SELF, WATER, LAT_SUBM_SOIL, TRAFFIC, LATSOIL, LAT_UNI, COVSOIL. SURFACE PRESSURE 144 x 3;
  UNIFORM: LAT_UNI 144, TRAFFIC 72, COVSOIL 72.
- Bottom Section: same 7 patterns. SURFACE PRESSURE 144 x 3; UNIFORM LAT_UNI 144; JOINT LOADS TRAFFIC 36, COVSOIL 36.
- 3-Sided Bridge: same 7 patterns. SURFACE PRESSURE 96 x 3; UNIFORM LAT_UNI 96, TRAFFIC 72, COVSOIL 72.
Loading Data defaults (all types where enabled): soil unit weight 18.8505, ka 0.33, depth of overburden 3.6576,
water 9.8023 at 3.048 below grade, traffic surcharge q 3.8304, LL surcharge p 3.8304, top structure w 14.5939 (kN, m).
Bottom Slab and Bottom Section K spring 15708.748. Pipes and Plates skipped (it froze SAP2000 earlier).

Bottom Slab redo, 2026-12-04 ~16:08 PC time (Cairo): File > New Model (kN, m, C; United States materials), Underground Concrete > Bottom Slab,
every default kept, OK, saved as tpl-ugbottomslab-redo.sdb, File > Export > SAP2000 .s2k with the MODEL DEFINITION root unticked and re-ticked
(Joint Load Assignments ticked, checked on screen) -> tpl-ugbottomslab-redo.s2k (742 lines). JOINT LOADS - FORCE is present:
TRAFFIC, TOP and COVSOIL rows (e.g. Joint=1 TRAFFIC F3=-0.711711608832, TOP F3=-4.44822072, COVSOIL F3=-11.700600298984861).
Note: COVSOIL at joint 1 is -11.7006 here, where the earlier notes above say -12.8109; this redo came from a fresh New Model with defaults.
