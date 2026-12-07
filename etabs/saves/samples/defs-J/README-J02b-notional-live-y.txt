=== J02b-notional-live-y (fresh copy of deletes\00-base.EDB, kN_m_C) OpenFile 0; patterns before: Dead,Live; base pattern used: Live ===
LoadPatterns.Add(CPM-NOTY, 12, 0, true) = 0
  row sent: CPM-NOTY,Live,0.003,Y
  header LoadPattern,BasePattern,LoadRatio,LoadDir
  Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
File.Save 0, ExportFile .e2k 0
-- read back --
  # Load Pattern Definitions - Auto Notional Loads (get 0, 1 rows)
  LoadPattern,BasePattern,LoadRatio,LoadDir
  CPM-NOTY,Live,0.003,Y
