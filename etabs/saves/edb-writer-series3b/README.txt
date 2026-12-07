Series 3b proof, ETABS 23.2.0 on Ahmed's PC, 2026-12-04 ~18:50-18:55 Cairo (PC operator thread).
14 engine-NNN files (edb-older-versions/engine-written/series3b) and their ETABS twins (samples/edits3 NNN; PC copy
etabs-block\edits3) copied to a work folder and opened with File.OpenFile in one visible ETABS: all 28 returned 0,
no message box. All patterns selected, every editable non-empty table dumped (GetTableForEditingCSVString, file units)
into engine-NNN-*/ and etabs-NNN-*/ (index.txt each; log.txt). 0 table failures. Nothing saved. Same table counts each pair.
Compare (summary.txt, cell by cell): the ONLY differing cells in all 14 are GUIDs (new/changed rows, incl. Point Object
Connectivity in 117/120 and Strip CSA1) and, in Steel I_Wide Flange, the Color + GUID that ETABS re-picks on load.
No value differs, including 120 (opening), 166/167 (grids), 175 (RS case) and 178 (Ritz).
