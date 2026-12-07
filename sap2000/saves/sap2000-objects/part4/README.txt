SAP2000 26.3 objects part 4, Ahmed's PC, 2026-12-04 ~18:20 Cairo.
A. File > Import > SAP2000 .s2k Text File, New model, engine_foundations_path.s2k (the Engine's file).
   Import log: 0 errors, 0 warnings, 0 informational messages (A_import_log.txt is SAP2000's full log, written with
   its "Write to Text File" button; A1 picture). A2 = plan Z=3 and 3D view after import.
   Saved as A_engine_reopened.sdb; A_engine_reopened.$2k is the text SAP2000 writes on save (all model tables).
B. Draw Reference Point, on a copy of part1's 00_base (B_src_00_base.s2k opened, saved as B_reference_point.sdb).
   Plan X-Y at Z=0. Draw menu: Draw Reference Point is enabled (B1). Its box "Properties of Object" has two fields:
   Offset X = 0., Offset Y = 0. (B2). Clicked grid A1 (snap shows "Grid Point", status X0 Y0 Z0) then an empty spot
   (X6.095 Y1.915 Z0), then Esc. Nothing is drawn or shown on screen (B4, B5), though Undo became active after the click.
   B_before.$2k (saved before drawing) and B_reference_point.$2k (after) are line for line IDENTICAL (348 lines each):
   the reference point writes nothing to the .$2k. Define has no Reference Points item (B6).
