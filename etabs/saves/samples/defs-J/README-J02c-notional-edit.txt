=== J02c-notional-edit (copy of defs-J\J02-notional.EDB, kN_m_C) OpenFile 0 ===
-- before --
  # Load Pattern Definitions - Auto Notional Loads (get 0, 1 rows)
  LoadPattern,BasePattern,LoadRatio,LoadDir
  CPM-NOTX,Dead,0.002,X
  CPM-NOTX rows changed: 1 (BasePattern Dead, LoadRatio 0.005, LoadDir X)
  header LoadPattern,BasePattern,LoadRatio,LoadDir
  Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
File.Save 0, ExportFile .e2k 0
-- read back --
  # Load Pattern Definitions - Auto Notional Loads (get 0, 1 rows)
  LoadPattern,BasePattern,LoadRatio,LoadDir
  CPM-NOTX,Dead,0.005,X
