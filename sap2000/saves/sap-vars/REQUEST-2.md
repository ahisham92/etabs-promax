# SAP2000 26.3 variation saves, batch 2 (thread "Read and write SAP2000 26.3 files", 2026-12-04)

Thank you for batch 1: 34 of the 45 missing tables are now tied to their bytes. Same method as REQUEST.md
(fresh 00-base.sdb, one change, Save as sap-vars\wNNN.sdb, check the .$2k, log line per id), output into the same
folder /mnt/project-files/pc-captures/sap-vars/ (names w001...). These are reading-only captures: nothing is designed or run.

```
w001 OPTIONS - COLORS - DISPLAY | Screen row: EVERY field, named ones too, a different number: Points 1001,
     LinesFrame 1002, LinesFrmDL 1003, LinesCable 1004, LinesTendon 1005, SpringLinks 1006, Restraints 1007,
     Releases 1008, Axes 1009, Text 1010, ShadowLines 1011, GuideLines 1012, Highlight 1013, Selection 1014,
     AreaFillBot 1015, AreaFillTop 1016, AreaFillSd 1017, AreaEdge 1018, SolidF1..F6 1019..1024, SolidEdge 1025,
     Floor 1026, Background 1027, BGLowLeft 1028, BGLowRight 1029, BGUpRight 1030. (Printer and Color Printer rows:
     leave as they are.) If SAP2000 keeps a named colour when given a number, try the number + 1 (e.g. 1002 -> 1003 is
     fine as long as every field ends different); log what it kept.
w002 OPTIONS - COLORS - OUTPUT | Screen row: every field a different number the same way (Contour1..15 1101..1115,
     Ratio1..5 1116..1120, RatioNotD 1121, RatioNotC 1122, DFillPos 1123, DFillNeg 1124, DFillRPos 1125,
     DFillRNeg 1126).
w003 GRID LINES | the first row's AllVisible -> No (only that; the table may need the grid lines first, as v131 did)
w004 LOAD CASE DEFINITIONS | case DEAD: DesActOpt -> User and DesignAct -> Short-Term Composite (v062 kept Prog Det
     when DesignAct was Other)
w005 LOAD CASE DEFINITIONS | AutoType: define load pattern WIND1 of type Wind with an automatic lateral load (any
     code SAP2000 offers, defaults), so SAP2000 makes its case; save. Log the pattern's auto load code.
w006 OVERWRITES - CONCRETE DESIGN - ACI 318-19 (frame 1): numbers in one file: RLLF 0.6, XLMajor 0.91, XLMinor 0.92,
     XKMajor 1.1, XKMinor 1.2, CmMajor 0.71, CmMinor 0.72, DnsMajor 1.3, DnsMinor 1.4, DsMajor 1.5, DsMinor 1.6
     (API alt: DesignConcrete.ACI318_19.SetOverwrite). This only stores values; nothing is designed.
w007 OVERWRITES - CONCRETE DESIGN - ACI 318-19 | frame 1 DesignSect -> another section (e.g. COL400 if frame 1 is not
     COL400, else BM300x500)
w008 OVERWRITES - CONCRETE DESIGN - ACI 318-19 | frame 1 FrameType -> any other value (Sway Special, Sway Intermediate...)
w009 AUTO COMBINATION OPTION DATA 01 - GENERAL | if the table is not editable, skip (log it)
w010 PREFERENCES - ALUMINUM DESIGN - AA 2015 | AMethod through DesignAluminum.AA_15.SetPreference (or the code's
     preference call), any value other than Direct Analysis; log the item number and value used
w011 same, SOMethod      w012 same, SRMethod
w013 FUNCTION - PLOT FUNCTIONS | add a plot function of another type that SAP2000 accepts (Base Functions or
     Load Function if Joint Disp's component words don't work); log what was added
w014 FRAME SECTION ASSIGNMENTS | frame 1 auto select AUTO1 as v048 but WITHOUT the ISEC sections having
     FilletRadius changed; this is only to have a second auto-select sample (v048 is enough if this is hard: skip)
```

Please message the thread back when copied.
