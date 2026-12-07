ETABS 23.2 tables A capture, 2026-12-04 (Ahmed's PC, scratch copies only, nothing analysed).

A) Editable-table dumps (GetTableForEditingCSVString, one CSV per non-empty table + index.txt, all load patterns
   selected for display first):
   ao-1/ (81 files), ao-2/ (84 files) from copies of samples/analysis-options/ao-1.EDB, ao-2.EDB.
   p0155-patterns.csv (also p0155/Load Pattern Definitions.csv): P0155 copy, all 15 patterns listed.

B) tables-a.EDB (+ .$et) from a copy of samples/edits/00-base.EDB; dump in tables-a/ (92 tables + index.txt).
   Every change and value, with the API return codes, is in README-build.txt. Summary:
   - Beam 31 uniform Dead 3.7 gravity; beam 32 trapezoid 2.1 -> 4.3 at relative 0.2 -> 0.8.
   - Floor 1: uniform Live 1.9 gravity; non-uniform A 0.3, B 0.4, C 0, D 1.1, Gravity, "Zero Negative Values".
   - Opening area 2 ((2,2)-(4,4) at z 6) with diaphragm D1 (same as floor 1).
   - Beam 33 end offsets I 0.31, J 0.47, rigid factor 0.5.
   - Material CUSER (concrete) user stress-strain curve (-0.003,-30000) (0,0) (0.0002,2500) kN/m2.
   - Patterns EQEC8 (EC8 2004 auto seismic), WEC1 (EC1 2005 auto wind), EQA710 (ASCE 7-10 seismic, user Fa 1.3,
     Fv 1.9), WA710 (ASCE 7-10 wind). ETABS filled every other field with its own defaults.
   - SAPFire: Multithreaded, Separate Process, 4 analysis threads, 2 parallel. Cracking MinTen 0.003, MinComp 0.001.
   - Tolerance 2 / 25. Graphics MaxFontSize 10. Misc Crosshairs Yes, AniSound No. Screen colour Beams Red.
   - P-delta Non-iterative Based on Mass (one row in the table, checked).
   - SC1: staged construction, 2 stages (add Story1 + Dead, add Story2 + Dead), results End Each Stage.

C) 16:45 addition: tables-a-SC-A/B/C.EDB (+ .$et) and .e2k (File.ExportFile). Saves are cumulative: SC-B holds
   SC-A and SC-B, SC-C holds all three. Values read back are in README-staged.txt:
   SC-A End Final Stage, Iterative Events (default), 200/50/24.
   SC-B Start and End Each Stage, Iterative Events (default), 200/50/24.
   SC-C End Each Stage, Events Only, MaxTotal 210, MaxNull 55, MaxEvents 26.
   Option names: NOTES.txt.
