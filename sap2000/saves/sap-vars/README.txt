SAP2000 26.3 one-change saves (sap-vars), 2026-12-04, Ahmed's PC. Every file starts from sap-edits\00-base.sdb opened fresh,
one change through DatabaseTables Get/SetTableForEditingArray + ApplyEditedTables (first row unless a row is named), or the
API call written in the log, then File.Save(vNNN.sdb); SAP2000 wrote vNNN.$2k beside each (all present).

log-final.txt = one line per id (final result). log.txt = every attempt in order (some ids were retried).
Totals: 114 OK, 2 PARTIAL (v062, v222), 11 REFUSED, 3 SKIPPED (v210, v211, v220: design is on hold, Ahmed 15:24 Cairo).

Notes:
- Group flags: group ALL refuses every flag change (stays as is). So v089 = 00-base + new group G2 (GroupDef.SetGroup, defaults),
  and v090-v103 = v089 with one G2 flag flipped. Diff v090-v103 against v089, not 00-base.
- Extra ids: v026b (time-dependent AutoSFSize 3 alone; v026 is TypeSize User + UserValSize 0.15), v122b same for COL400.
- v005.sdb exists from a first run but SAP2000 kept Force32Bit=No, so it equals 00-base in that field.
- v049: gravity load (Dir 10) is refused with CSys Local (returns 1); saved with CSys Global. v050 saved with CSys Local Dir 2
  (Dir 2 with GLOBAL returns 1).
- v110/v112 CoupModType: SAP2000 refused Modified Darwin-Pecknold and Uncoupled for steel/rebar, took None. v111 concrete: refused
  Von Mises, Mohr-Coulomb, Drucker-Prager; took None.
- v131 edits the first GRID LINES row (GLOBAL X 0): GridID A, Secondary, Red, Visible No, BubbleLoc Start, BubbleSize 3.25.
- v221/v222: only the colour fields that held numbers (custom colours) were renumbered 1001.., 2001.., 3001..; named colours
  (Red, Gray4 ...) were left. Darkness/Transpare/RatioVal set as asked. v222: 3 of 37 not kept (see log).
- v030 Database Format Types: ApplyEditedTables returns 1 with an empty log (not importable). v185-v187 AA 2015 AMethod/SOMethod/
  SRMethod: every value tried was not kept. v140: Type "Joint Disp" accepted but no Component word tried was recognized.
