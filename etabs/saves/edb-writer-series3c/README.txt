Series 3c proof, ETABS 23.2.0 on Ahmed's PC, 2026-12-04 Cairo evening (PC operator thread).
engine-written/series3b engine-164-pier-section-general-PS1.EDB and engine-174-function-TH-user-TH1.EDB and their
ETABS twins (edits3 164, 174) copied to a work folder and opened with File.OpenFile in one visible ETABS: all 4 returned 0,
no message box. All patterns selected, every editable non-empty table dumped (file units) into engine-NNN-*/ and
etabs-NNN-*/ (log.txt). 0 table failures. Nothing saved. Table counts equal: 164 123/123, 174 129/129.
Compare (summary.txt, cell by cell): the only differing cells are GUIDs (Strip Object Connectivity; in 174 also the
user time-history function TH1 row) and, in Steel I_Wide Flange, the Color + GUID that ETABS re-picks on load.
No value differs; the General Pier section table (PS1) and the TH1 function values are identical.
