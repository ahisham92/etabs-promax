# SAP2000 26.3 variation saves, batch 3 (thread "Read and write SAP2000 26.3 files", 2026-12-04)

Thank you for batch 2: pile-26 now reads 58 of 64 tables the way SAP2000 exports them. Auto-select files (w014, v048) now read byte for byte.

One file still does not read: w005. Its automatic wind load (record "AutoWind", format 14) has nested records (AutoExposure...). With one sample I can't tell lists from fixed fields. Real models often have automatic wind and seismic loads, so this matters more than the last few tables.

Method: the same as before. Start from a fresh 00-base.sdb, make one change, Save as sap-vars\xNNN.sdb, check the .$2k, and log one line per id. Output goes to the same folder, /mnt/project-files/pc-captures/sap-vars/ (names x001...). These are reading-only captures: nothing is designed or run.

```
x001 Load pattern WIND1, type Wind, auto lateral load ASCE 7-16, ALL defaults (no change to any wind value). Log the code.
x002 Same as x001, but wind speed 60 and exposure type C (or any exposure other than the default). Log both.
x003 Same as x001, but the exposure is from extents of area objects or user-defined, not from diaphragms (whichever
     SAP2000 offers). Log which one.
x004 Two wind patterns, WIND1 and WIND2, both ASCE 7-16; WIND2 at wind direction angle 90. Log the angle.
x005 Load pattern EQX, type Quake, auto lateral load ASCE 7-16, all defaults. Log the code.
x006 Same as x005 with Ss 1.5, S1 0.6, R 8 (any three other values SAP2000 accepts). Log what was kept.
x007 Load pattern WIND1 with a wind code other than ASCE 7-16 (for example ASCE 7-10 or Eurocode 1-2005), defaults.
x008 FRAME SECTION PROPERTIES 01: a General section (Define > Frame Sections > Add > General, or PropFrame.SetGeneral)
     with I23 = 0.001 and every other number a distinct value. If CGOffset3/CGOffset2/EccV2/EccV3 can be set
     anywhere (table edit or API), set them to 0.01, 0.02, 0.03, 0.04. Log what was kept.
x009 FUNCTION - PLOT FUNCTIONS: try the API (Func.FuncPlot..., or whatever adds a plot function) for a Base Function
     type and a Load Function type. Log what was added, or that nothing could be.
x010 AUTO WAVE 3: change WaveType, KinFactor and WaveTheory of the existing wave (table edit or API), each a value other
     than the base. One file is fine; log the values.
```

Please message the thread back when copied.
