=== J05-pier-llrf (fresh copy of big-test\models\run-copy.EDB opened as J05-work.EDB, saved as J05-pier-llrf.EDB; kN_m_C) ===
OpenFile 0; units 0
First try (ACI 318-08 table, as asked): C1 at ST-00-GF-TOC LLRF 0.9 sent, Set 0 Apply 0 errors 0 with an EMPTY import log, and LLRF read back 0. The model's shear wall code is ACI 318-19 (the only non-empty Pier Design Overwrites / Shear Wall Design Preferences tables are ACI 318-19 and ACI 530-11 Masonry), so ETABS ignores the 318-08 table. This file uses the ACI 318-19 table.
Note: no pier is named ST-00-GF-TOC (pier labels P1, C1-C11, W1-W14), so this edits the first pier row at story ST-00-GF-TOC (C1).
TABLE Shear Wall Pier Design Overwrites - ACI 318-19: get 0, 137 rows; header Story,Pier,DoDesign,SDGrade,LLRF,Seismic,PierSecType,PierSecBot,PierSecTop,EndBar,EdgeBar,EdgeBarSpc,ClearCover,ThkBot,LenBot,DB1LBot,DB2LBot,DB1RBot,DB2RBot,ThkTop,LenTop,DB1LTop,DB2LTop,DB1RTop,DB2RTop,Material,DesignCheck,CheckCompBlock,PTMax,PCMax
  before: ST-00-GF-TOC,C1,Yes,Program Determined,0,Program Determined,Program Determined,,,16,16,0.2,0.03,,,,,,,,,,,,,Program Determined,Design,No,,
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Shear Wall Pier Design Overwrites - ACI 318-19 Table:  137 of 137 records successfully read / Shear Wall Pier Design Overwrites - ACI 318-19 Table:  137 of 137 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back after save (137 rows) --
  Story,Pier,DoDesign,SDGrade,LLRF,Seismic,PierSecType,PierSecBot,PierSecTop,EndBar,EdgeBar,EdgeBarSpc,ClearCover,ThkBot,LenBot,DB1LBot,DB2LBot,DB1RBot,DB2RBot,ThkTop,LenTop,DB1LTop,DB2LTop,DB1RTop,DB2RTop,Material,DesignCheck,CheckCompBlock,PTMax,PCMax
  ST-00-GF-TOC,C1,Yes,Program Determined,0.9,Program Determined,Program Determined,,,16,16,0.2,0.03,,,,,,,,,,,,,Program Determined,Design,No,,
