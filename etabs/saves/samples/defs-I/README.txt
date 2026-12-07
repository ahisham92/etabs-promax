Batch I (definitions), ETABS 23.2 on Ahmed's PC, 2026-12-05.
Each family = fresh copy of deletes\00-base.EDB (md5 4ac6da57..., same as samples/edits/00-base.EDB), units kN_m_C.
Route: DatabaseTables GetTableForEditingArray -> SetTableForEditingArray -> ApplyEditedTables, one table per apply
(I02: all 13 hinge tables then one apply). Rows from spec/<family>.spec. Then File.Save + ExportFile(.e2k).
Every same-family table that already had rows was re-sent unchanged with it, because an interactive table import
deletes items of that family that are not sent. Each README-<family>.txt lists every table, rows sent, Set/Apply
results, ETABS's import log, and the rows read back after save.

Files: I01-links, I02-hinges, I03-functions-th, I04-functions-rs, I05-functions-other, I06-auto-loads,
I07-load-cases, I08-sections, I09-design, I10-trapezoid (.EDB, .e2k, README each). All saved with Save 0, export 0.
proof.txt: every file reopened with File.OpenFile = 0 and its counts.

Refusals / changes by ETABS:
- I02: Fiber PM3 and Fiber PM2M3: "Item SSC1 not recognized; default value assumed" (material stress-strain curve, 4 errors).
  Keys not in the editing header (dropped): CurveAngle (Interacting M2M3), CurveAngle+CurveForce (PM2, PM2M3), FiberNum (Fiber).
- I01: Multilinear Elastic TransPoint not in editing header (dropped).
- I04: Eurocode8-2004 row sent Name-only; ETABS filled its defaults.
- I06: Auto Notional Loads: "Load Direction: Item Global X not recognized; default value assumed".
  Patterns made by API LoadPatterns.Add (all returned 0). ASCE 7-22 Smax/Tmax not importable (dropped).
- I09: Lateral Displacement Targets row skipped ("Load case C1 has not been defined"); Shear Wall Pier Design
  Overwrites ACI 318-19 / 318-14 have no rows on this model (pier P1 has no wall), so that op was skipped.
- Generated functions: Time/Value columns are not importable (dropped); ETABS generates the points.
- I05/I07 extras and I08/I09 rows were made here from the spec, not taken from an every-button run.
- No ETABS table exists for Joint Pattern, Cable, Solid, Area Section or frequency-dependent link properties.
- I10 trapezoid: the table route (Concrete Trapezoid table) turned CPM-TRAP into Concrete Rectangular (area 0.24)
  and deleted ConcCol, ConcBm, BM300x600 even with siblings re-sent. Kept as I10-trapezoid-table-route.*.
  I10-trapezoid.EDB was made in ETABS's own form instead (Define > Section Properties > Frame Sections > Add New
  Property > Concrete Trapezoid, 4000Psi, 600/400/300 mm). Its README has the trapezoid row and the Summary row
  (Area 0.21, J 0.005445, I33 0.006257, I22 0.002188, As2 0.1749, As3 0.1785 ...) plus full-precision API values.
