=== L07-disp-target-off (fresh copy of deletes\00-base.EDB, kN_m_C) OpenFile 0, SetPresentUnits(6) 0 ===
point label 1 @ Story2 = unique 19 (0)
header StaticCase,UniqueName,MaxDispl,Active
row sent: Dead,19,0.05,No (not in header: Story,PointLabel); Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
File.Save 0, ExportFile .e2k 0
# Design Optimization - Lateral Displacement Targets (get 0, 1 rows)
  StaticCase,UniqueName,MaxDispl,Active
  C1,19,0.05,No
NOTE: the .e2k for an inactive target is: LATERALOPTIMIZATION LOAD "Dead" DISP 50 POINT "1" STORY "Story2" (no ACTIVE keyword). The table reads the case back as C1. Its header is StaticCase,UniqueName,MaxDispl,Active (no Story or PointLabel columns), so it was sent as UniqueName 19 (label 1 at Story2).
