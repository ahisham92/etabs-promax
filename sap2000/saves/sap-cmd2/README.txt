sap-cmd2 - SAP2000 26.3 saves, 2026-12-06 (PC operator). All saves File.Save = 0; .$2k written by SAP2000 on save.
Bases: pile = sap-cmd\base\P01.sdb, S00-26 = sap-cmd\base\S00-26.sdb.
D01 pile: LoadPatterns.Add CPM-LIVE type 3 = 0.
D02 pile: Add CPM-OTHER type 8 = 0.
D03 pile: Add CPM-SDL type 2 = 0.
D04 pile: Add CPM-EQA (seismic) by API, then ASCE 7-16 picked in the Load Patterns form, form defaults kept, OK.
    GetAutoSeismicCode = "ASCE 7-16". GetASCE716: nDir F,T,F; ecc 0.05; PeriodFlag 2; Ct 0; R 8; Omega 3; Cd 5.5; I 1;
    Ss 2.29; S1 0.869; TL 8; SiteClass 2 (B); Fa 0.9; Fv 0.8. Form also showed Ct 0.028 / x 0.8.
D06 S00-26: Add CPM-EQA = 0; AutoSeismic.SetASCE716(CPM-EQA, {F,T,F}, 0.05, 2, 0, 0, false, 0, 0, 8, 3, 5.5, 1, 2.29, 0.869, 8, 2, 0.9, 0.8) = 0
    (D04's values, by API). GetAutoSeismicCode after save = "ASCE 7-16".
D07-D11 pile: AreaObj.SetLoadUniform(62, DEAD, -2, dir, replace=True, CSys) = 0:
    D07 dir 4 Global; D08 dir 5 Global; D09 dir 1 Local; D10 dir 2 Local; D11 dir 11 Global.
    (Area 62 also keeps its existing Live GLOBAL dir 10 load 2.0394.)
D12 pile: SetLoadUniform(62, DEAD, 1.5, dir 10, replace=False) = 0. The base had no DEAD load on area 62, so it is the only DEAD load there.
D17a pile: SetMaterial(CPM-A, 2) = 0, SetMaterial(CPM-B, 2) = 0, SetRectangle(CPM-SEC, CPM-B, 0.5, 0.3) = 0.
D17b (from D17a): PropMaterial.Delete(CPM-A) = 0.
SAP2000 lost its window ~13:05 UTC (OpenFile returned 1); ended and restarted 13:13 UTC (Ahmed OK); OpenFile then 0. D05, D13-D16 made in the fresh SAP2000.
D05 pile: Add CPM-WA type 6 = 0, then Load Patterns form: Auto Lateral = ASCE 7-16, Modify Lateral Load Pattern, defaults kept, OK.
    Form defaults: Exposure from Extents of Rigid Diaphragms; Wind Direction Angle 0; Windward Cp 0.8; Leeward Cp 0.5;
    Case Create All Cases; e1 0.15; e2 0.15; Wind Speed 70 mph; Exposure B; Kzt 1; Gust 0.85; Kd 0.85; Exposure Height Program Calculated.
    GetAutoWindCode = "ASCE 7-16". Create All Cases made generated patterns CPM-WA-2..CPM-WA-12 (12 rows in AUTO WIND - ASCE 7-16, Angle/ASCECase/E1/E2 per case).
D13 pile: grid form, Z Add (new row at 40, blank ID), ordinate typed 10, OK, OK. Save 0.
D14 pile: same, ordinate -5. Save 0.
D15 pile: grid form, select Z2 (20), Delete, OK, OK. No message. Save 0.
D16 C06 copy (X has only line B at 40): select B, Delete -> X table empty; OK, OK. SAP2000 showed NO message. Save 0.
    The .$2k shows SAP2000 kept ONE X line anyway: AxisDir=X with no GridID, XRYZCoord=0 (B at 40 gone).
