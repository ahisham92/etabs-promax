=== J02-notional (fresh copy of deletes\00-base.EDB, kN_m_C) ===
OpenFile 0; SetPresentUnits(6) 0
API LoadPatterns.Add(CPM-NOTX, 12, 0, true) = 0
TABLE Load Pattern Definitions - Auto Notional Loads: get 0, 0 rows; header LoadPattern,BasePattern,LoadRatio,LoadDir
  row sent: CPM-NOTX,Dead,0.002,X
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Load Pattern Definitions - Auto Notional Loads Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Notional Loads Table:  1 of 1 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back after save --
# Load Pattern Definitions - Auto Notional Loads (1 rows)
  LoadPattern,BasePattern,LoadRatio,LoadDir
  CPM-NOTX,Dead,0.002,X
