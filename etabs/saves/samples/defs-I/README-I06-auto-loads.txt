=== I06-auto-loads (fresh copy of 00-base.EDB, kN_m_C, DatabaseTables SetTableForEditingArray + ApplyEditedTables per table) ===
API LoadPatterns.Add(CPM-EQ22, type 5, sw 0) = 0
API LoadPatterns.Add(CPM-EQUC, type 5, sw 0) = 0
API LoadPatterns.Add(CPM-W16, type 6, sw 0) = 0
API LoadPatterns.Add(CPM-NOTX, type 12, sw 0) = 0
TABLE Load Pattern Definitions - Auto Seismic - ASCE 7-22 | Name=CPM-EQ22 | 1 row(s) sent | not in editing header, dropped: Smax,Tmax
  sent unchanged with it (same item family, so ETABS deletes nothing): Load Pattern Definitions (6 rows, set 0)
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read / Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read
TABLE Load Pattern Definitions - Auto Seismic - User Coefficient | Name=CPM-EQUC | 1 row(s) sent
  sent unchanged with it (same item family, so ETABS deletes nothing): Load Pattern Definitions (6 rows, set 0); Load Pattern Definitions - Auto Seismic - ASCE 7-22 (1 rows, set 0)
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - User Coefficient Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read / Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - User Coefficient Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read
TABLE Load Pattern Definitions - Auto Wind - ASCE 7-16 | Name=CPM-W16 | 1 row(s) sent
  sent unchanged with it (same item family, so ETABS deletes nothing): Load Pattern Definitions (6 rows, set 0); Load Pattern Definitions - Auto Seismic - ASCE 7-22 (1 rows, set 0); Load Pattern Definitions - Auto Seismic - User Coefficient (1 rows, set 0)
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - User Coefficient Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Wind - ASCE 7-16 Table:  1 of 1 records successfully read / Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - User Coefficient Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Wind - ASCE 7-16 Table:  1 of 1 records successfully read
TABLE Load Pattern Definitions - Auto Notional Loads | Name=CPM-NOTX | 1 row(s) sent
  sent unchanged with it (same item family, so ETABS deletes nothing): Load Pattern Definitions (6 rows, set 0); Load Pattern Definitions - Auto Seismic - ASCE 7-22 (1 rows, set 0); Load Pattern Definitions - Auto Seismic - User Coefficient (1 rows, set 0); Load Pattern Definitions - Auto Wind - ASCE 7-16 (1 rows, set 0)
  Set 0 Apply 0 fatal 0 errors 1 warnings 0 log: Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - User Coefficient Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Wind - ASCE 7-16 Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Notional Loads Table:  1 of 1 records successfully read / Load Pattern Definitions Table:  6 of 6 records successfully read / Load Pattern Definitions - Auto Seismic - User Coefficient Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Seismic - ASCE 7-22 Table:  1 of 1 records successfully read / Load Pattern Definitions - Auto Wind - ASCE 7-16 Table:  1 of 1 records successfully read / *** Error Message 1 *** / Table name:  LOAD PATTERN DEFINITIONS - AUTO NOTIONAL LOADS / Field name:  LOAD DIRECTION / Record:  1 / Item Global X not recognized; default value assumed / Load Pattern Definitions - Auto Notional Loads Table:  1 of 1 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back from ETABS after save --
# Load Pattern Definitions - Auto Seismic - ASCE 7-22
  Name,IsAuto,XDir,XDirPlusE,XDirMinusE,YDir,YDirPlusE,YDirMinusE,EccRatio,TopStory,BotStory,OverStory,OverDiaph,OverEcc,PeriodType,CtAndX,UserT,MethodType,RSFunc,Sds,Sd1,TL,SiteClass,S1,R,I,Omega,Cd
  CPM-EQ22,No,Yes,No,No,No,No,No,0.05,Story2,Base,,,,Program Calculated,0.028; 0.8,,Method 2,,1.93,1.45,8,DEFAULT,0.869,8,1,3,5.5
# Load Pattern Definitions - Auto Seismic - User Coefficient
  Name,IsAuto,XDir,XDirPlusE,XDirMinusE,YDir,YDirPlusE,YDirMinusE,EccRatio,TopStory,BotStory,OverStory,OverDiaph,OverEcc,C,K
  CPM-EQUC,No,No,No,No,Yes,No,No,0.05,Story2,Base,,,,0.06,1.2
# Load Pattern Definitions - Auto Wind - ASCE 7-16
  Name,IsAuto,Exposure,TopStory,BotStory,Parapet,ParapetHt,UserCp,UserCpw,UserCpl,ASCECase,e1,e2,WindSpeed,ExpType,GrdElevFact,kzt,GustFact,Kd,SolidGross,Set,WidthType,Angle,Story,Diaphragm,Width,Depth,X,Y
  CPM-W16,No,Diaphragms,Story2,Base,No,,No,,,Create All,0.15,0.15,85,B,1,1,0.85,0.85,,,,,,,,,,
# Load Pattern Definitions - Auto Notional Loads
  LoadPattern,BasePattern,LoadRatio,LoadDir
  (no row for CPM-NOTX)
