b14-colours-display and b15-colours-output, ETABS 23.2 on Ahmed's PC, 2026-12-04 ~22:15 Cairo.
Each is a copy of base\00-base.EDB, one table edited through the editable tables API
(GetTableForEditingCSVString / SetTableForEditingCSVString / ApplyEditedTables), then File.Save.

b14: table "Options - Colors - Display", values exactly as REQUEST.txt asks (Screen 1001..1027, Printer 2001..2027,
     Color Printer 3001..3027; Trans*/Darkness 0.11..0.17, 0.21..0.27, 0.31..0.37). Sent table: b14-sent.csv.
b15: table "Options - Colors - Output", colour cells in column order Screen Classic 4001..4033, Screen GrayScale
     5001..5033, Printer 6001..6033, Color Printer 7001..7033 (33 colour cells per row: Contour1-15, Ratio1-5,
     RatioNotD, HState1-5, HStatus1-4, DFillPos, DFillNeg, DFillRange); TransContours 0.15/0.25/0.35/0.45,
     RatioVal1..4 0.51/0.62/0.73/0.84 on every row, TransDiag 0.16/0.26/0.36/0.46. Sent table: b15-sent.csv.

Refused cells: NONE. Both applied with 0 errors, 0 warnings; readback equals what was sent, cell for cell
(apply logs: b14-apply-log.txt, b15-apply-log.txt).
Note: the base model's values mix names (Red, Gray4, DarkCyan ...) and numbers (10507331 ...); after the edit every
cell reads back as the plain number, since none of these numbers matches a named colour.
Note: the .e2k export holds no Options colour data (no 1001-1027 or 4001-7033 value appears in either .e2k or .$et), so the .EDB and the table CSVs are the record.
Files: <name>.EDB, .$et, .e2k, and folder <name>/ with all 80 non-empty importable tables as CSV (N-mm-C) + index.txt.
