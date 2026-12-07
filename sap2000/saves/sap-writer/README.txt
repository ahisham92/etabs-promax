SAP2000 26.3 writer batch x (REQUEST.md), saved 2026-12-04 about 16:27-16:37 PC time (Cairo) on Ahmed's PC.
Each xNNN.sdb = a fresh copy of sap-edits\00-base.sdb opened in SAP2000, one change through the API (or table edit),
File.Save(""); xNNN.$2k is what SAP2000 wrote beside it. log.txt has one line per save with the exact call and its
return code (0 = done, 1 = refused). Later lines marked REDO replace the earlier line for the same id.

Notes on calls that differ from the request (SAP2000 26.3 API):
- x005 FrameObj.SetGroupAssign(31, ALL, Remove) returned 1: SAP2000 refuses removing from ALL. File saved unchanged.
- x009 SetOConcrete_1 with SSHysType 4 is refused (1); saved with SS 2 Hys 2 (the defaults), Fc 50000, eFc 0.002, eu 0.005.
- x013 SetDampingBasic is not in 26.3; PropMaterial.SetDamping used.
- x014 done by table edit "Material Properties 02 - Basic Mechanical Properties" (table keys are mixed case in 26.3).
- x016 SetRebarProp is not in 26.3; PropRebar.SetProp used.
- x018 COL400's bars are #9 and #4 ties, so COL600 uses those.
- x024 LoadPatterns.Delete(LIVE) refused (1, used by case LIVE). File saved unchanged.
- x041 Auto Wave 3 table: the WAVE2 row was accepted (apply 0, no errors) but SAP2000 did not keep it; x041.$2k has
  only the Default wave. Treat as not stored.
- x044a / x060a / x061a are the intermediate saves; x044, x060, x061 are the delete steps from them.
- x055 SAP2000 has no PointObj.SetDiaphragm: ConstraintDef.SetDiaphragm(D1, Z) + PointObj.SetConstraint on 14 and 15.
- x062 Section Cuts 1 - General by table (G2 made as in x004 first). With only CutName, DefinedBy, Group, ResultType,
  DefaultLoc=Yes given, SAP2000 filled GlobalX/Y/Z 6,6,3 and angles 0 and gave 3 warnings for blank AngleA/B/C
  (x062-import-log.txt).
