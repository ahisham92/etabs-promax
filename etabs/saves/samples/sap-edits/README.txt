SAP2000 26.3.0 (Plus 64-bit) edit series, made 2026-12-04 ~13:50 Cairo on Ahmed's PC through the SAP2000 API
(CSI ProMax plug-in started from SAP2000 Tools > myCsiProMaxSapPlugin, run_etabs_code), kN-m. Each file is
the previous one plus one edit, saved with File.Save(<new path>).

pile-26: "PILE 1200 MM.sdb" opened in 26.3 and saved unchanged as pile-26.sdb (the original is in
  live-bridge/program-tables/models/sap26/).
00-base: File.NewBlank (no grid lines); 4000Psi; COL400 (0.4x0.4), BM300x500, BM300x600 rectangles; SLAB200 shell
  thin 0.2; 3x3 column lines at 0/6/12 m, 2 levels of 3 m: 18 columns, 24 beams; area "1" at z=6 over (0,0)-(6,6);
  9 base joints fixed; patterns DEAD + LIVE; combo COMB1 = 1.2 DEAD + 1.6 LIVE.
01: joint "28" at (15,0,0).  02: frame "43" joints 12-24 ((6,0,6)-(12,6,6)), BM300x500.  03: frame 43 -> BM300x600.
04: frame 43 deleted.  05: area "2" at z=6 over (6,0)-(12,6).  06: joint 28 moved +0.5 X (EditGeneral.Move) -> (15.5,0,0).
07: new section COL500 (0.5x0.5).  08: pattern LL2 (Live) + 5 kN/m gravity distributed load on frame 31 (0,0,6)-(6,0,6).
09-analysed: saved as 09, RunAnalysis (2.8 s), then File.Save("") -> locked, DEAD/MODAL/LIVE/LL2 status 4.
  09-files/ = every 09-analysed.* file right after that save (.K_0/.K_I/.K_J/.K_M, .msh, .Y, .Y$$, .Y00-.Y05, .Y_, .Y_1).
10-unlocked: SetModelIsLocked(false) (deleted the .K/.Y/.msh files beside 09; .LOG/.OUT stay), then Save(new path).
  Case status back to 1.
11-extras (optional set): nonlinear static case NLSTAT (DEAD 1 + LIVE 0.5, P-delta); material C40 (E 32e6, v 0.2)
  as material overwrite on frame 1; mass source MSSRC1 from loads (DEAD 1, LIVE 0.25), made default; curved frame
  CURVED1 (0,12,6)-(6,15,6) BM300x500, "Circular Arc - 3rd Point Coords" (2.5,14.5,6), 8 segments.

TEXT FILES: every save writes <name>.$2k (the full model database as text, tables in alphabetical order, first
  line "File ... was saved on ...") and <name>.ico. The $2k is SAP2000's own complete text of the .sdb, so it is the
  text beside each .sdb. The API has no .s2k export (cFile has no ExportFile).
  00-base.export-DEAD-only.s2k is a File > Export > SAP2000 .s2k of 00-base for comparison. Its Choose Tables
  form had "Load Patterns 1 of 2 selected", so LIVE, COMBINATION DEFINITIONS and some tables are left out. It also
  has the header line (ProgramName=SAP2000 Version=26.3.0 ...), GRID LINES, and computed columns the $2k lacks
  (JOINT COORDINATES GlobalX/Y/Z, CONNECTIVITY - FRAME Length/CentroidX/Y/Z).
CAUTION: when saves come a fraction of a second apart, SAP2000 skipped the .$2k for 01, 05 and 10. Those three were
  opened again and saved with File.Save("") to write it, so 01/05/10 .sdb are open+save copies: about 5 KB larger
  than a first save (61,752 -> 66,441 for 01) and their .ico grew too. Compare 01/05/10 with that in mind.
