=== K01-hinges (fresh copy of 00-base.EDB, kN_m_C; NOTE: spec degrading values DegTens f0/f1/f2 1.1/1.2/1.3 -> 0.93/0.92/0.91 and DegComp 1.4/1.5/1.6 -> 0.96/0.95/0.94, because ETABS refuses values outside 0<f<=1 and "Tension f1 cannot exceed f0"; each hinge table set once with all its rows with SetTableForEditingArray, every other non-empty Hinge Definitions table resent unchanged, then ONE ApplyEditedTables) ===
TABLE Hinge Definitions - Moment M3 | Name=K-M3-PIVOT | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=K-M3-DEG | 9 row(s) added
TABLE Hinge Definitions - Axial P | Name=K-P-DEG | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=K-M3-CONC | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=K-M3-BRB | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=K-M3-PIVOT-ETA0 | 9 row(s) added
SET Hinge Definitions - Moment M3: 45 rows, Set 0
SET Hinge Definitions - Axial P: 9 rows, Set 0
resent unchanged: 
Apply 0 fatal 0 errors 0 warnings 0 log: Hinge Definitions - Axial P Table:  9 of 9 records successfully read / Hinge Definitions - Moment M3 Table:  45 of 45 records successfully read / Hinge Definitions - Axial P Table:  9 of 9 records successfully read / Hinge Definitions - Moment M3 Table:  45 of 45 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back from ETABS after save --
# Hinge Definitions - Moment M3
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  K-M3-PIVOT,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Pivot,11,12,0.71,0.72,0.3,,,,,,,,,,,,,,,,,,,,,,,,,,e51a24a4-ab92-40b3-a278-d8e21aff8bfe
  K-M3-PIVOT,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-PIVOT,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-PIVOT,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-PIVOT,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  K-M3-DEG,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Degrading,,,,,,,,,,,,,,,,No,0.93,0.92,0.91,5.5,10.5,0.11,0.96,0.95,0.94,6.5,11.5,0.12,0.21,0.31,2ef2d1cc-6ecd-470f-8a24-d6e6b20a7c85
  K-M3-DEG,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-DEG,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-DEG,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-DEG,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Axial P
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosForSF,SSPosDispSF,SSNegForSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  K-P-DEG,Yes,No,No,Force-Displacement,A,0,0,Yes,No,,0.02,,,,,,,Drops to Zero,,,,1,3,5,,,,Degrading,,,,,,,,,,,,,,,,No,0.93,0.92,0.91,5.5,10.5,0.11,0.96,0.95,0.94,6.5,11.5,0.12,0.21,0.31,923e2aa2-2765-4fa9-a893-cea1e896a0e3
  K-P-DEG,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-P-DEG,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-P-DEG,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-P-DEG,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  K-M3-CONC,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Concrete,,,,,,0.4,,,,,,,,,,,,,,,,,,,,,,,,,c406c85d-8752-4843-b419-f6c63bfcce6f
  K-M3-CONC,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-CONC,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-CONC,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-CONC,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  K-M3-BRB,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,BRB Hardening,,,,,,,Yes,1,25,50,0,,,,,,,,,,,,,,,,,,,,54a77299-550a-4762-83b5-6ae914302d65
  K-M3-BRB,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-BRB,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-BRB,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-BRB,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  K-M3-PIVOT-ETA0,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Pivot,10,10,0.7,0.7,0,,,,,,,,,,,,,,,,,,,,,,,,,,d4f03b05-aa49-4ce8-b546-a33ad9a42965
  K-M3-PIVOT-ETA0,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-PIVOT-ETA0,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-PIVOT-ETA0,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  K-M3-PIVOT-ETA0,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
