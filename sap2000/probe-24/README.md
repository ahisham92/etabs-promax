# SAP2000 24.0.0 API probe (Ultimate), 2026-12-23

Ahmed's probe from #802: plain API calls on copies of three CSI examples, SAP2000 hidden, no CSI ProMax code.
`out.txt` is the whole answer, `Probe.cs` and `run.ps1` are what ran. One addition to the list: A8 was done twice,
in the same SAP2000 and in a newly started one.

- **A (AISC LRFD-93 SFD Ex002):** setting "Material Properties 01 - General" back unchanged loses nothing. Setting
  "Frame Section Properties 01 - General" back unchanged does: ApplyEditedTables returns 1 with an empty log, and
  GetAllTables falls from 1556 to 1268 tables with "Base Reactions" gone. After RunAnalysis it is 186 tables, 7 available.
  Results.BaseReact still answers (1 result, Fz 1400). Save and reopen in the same SAP2000 does not cure it; a newly
  started SAP2000 does (1556 tables, Base Reactions 1 row).
- **B (TS 500 Ex001):** SAP2000 24 does not take the Auto Wave 3 row. Apply returns 0 with no table in the log, and the
  row stays SWaterDepth 45, WaveHeight 18, for both 1800/720 and 45/18.
- **C (AA 2015 Ex008):** the Auto Combination row applies (1 of 1 read) and reads back the same both ways.
  DesignAluminum.SetComboAutoGenerate(true) turns AutoGen to Yes.
