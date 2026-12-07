=== I02-hinges (fresh copy of 00-base.EDB, kN_m_C; all 13 hinge tables set with SetTableForEditingArray, every other non-empty Hinge Definitions table resent unchanged, then ONE ApplyEditedTables) ===
TABLE Hinge Definitions - Moment M3 | Name=CPM-FH-M3 | 9 row(s) sent | Set 0
TABLE Hinge Definitions - Axial P | Name=CPM-FH-P | 9 row(s) sent | Set 0
TABLE Hinge Definitions - Torsion T | Name=CPM-FH-T | 9 row(s) sent | Set 0
TABLE Hinge Definitions - Shear V2 | Name=CPM-FH-V2 | 9 row(s) sent | Set 0
TABLE Hinge Definitions - Interacting M2M3 | Name=CPM-FH-MM | 5 row(s) sent | Set 0 | not in editing header, dropped: CurveAngle
TABLE Hinge Definitions - Interacting PM2 | Name=CPM-FH-PM2 | 15 row(s) sent | Set 0 | not in editing header, dropped: CurveAngle,CurveForce
TABLE Hinge Definitions - Interacting PM2M3 | Name=CPM-FH-PMM | 55 row(s) sent | Set 0 | not in editing header, dropped: CurveAngle,CurveForce
TABLE Hinge Definitions - Parametric - Concrete PM2M3 | Name=CPM-FH-PC | 1 row(s) sent | Set 0
TABLE Hinge Definitions - Parametric - Steel PM2M3 | Name=CPM-FH-PS | 1 row(s) sent | Set 0
TABLE Hinge Definitions - Fiber PM3 | Name=CPM-FH-F3 | 2 row(s) sent | Set 0 | not in editing header, dropped: FiberNum
TABLE Hinge Definitions - Fiber PM2M3 | Name=CPM-FH-F23 | 2 row(s) sent | Set 0 | not in editing header, dropped: FiberNum
TABLE Hinge Definitions - Force Controlled - Moment M3 | Name=CPM-FH-FC-M3 | 1 row(s) sent | Set 0
TABLE Hinge Definitions - Force Controlled - Interacting PM2M3 | Name=CPM-FH-FC-PMM | 1 row(s) sent | Set 0
resent unchanged: 
Apply 0 fatal 0 errors 4 warnings 0 log: Hinge Definitions - Axial P Table:  9 of 9 records successfully read / Hinge Definitions - Shear V2 Table:  9 of 9 records successfully read / Hinge Definitions - Torsion T Table:  9 of 9 records successfully read / Hinge Definitions - Moment M3 Table:  9 of 9 records successfully read / Hinge Definitions - Interacting M2M3 Table:  5 of 5 records successfully read / Hinge Definitions - Interacting PM2 Table:  15 of 15 records successfully read / Hinge Definitions - Interacting PM2M3 Table:  55 of 55 records successfully read / Hinge Definitions - Parametric - Concrete PM2M3 Table:  1 of 1 records successfully read / Hinge Definitions - Parametric - Steel PM2M3 Table:  1 of 1 records successfully read / Hinge Definitions - Fiber PM3 Table:  2 of 2 records successfully read / Hinge Definitions - Fiber PM2M3 Table:  2 of 2 records successfully read / Hinge Definitions - Force Controlled - Moment M3 Table:  1 of 1 records successfully read / Hinge Definitions - Force Controlled - Interacting PM2M3 Table:  1 of 1 records successfully read / Hinge Definitions - Axial P Table:  9 of 9 records successfully read / Hinge Definitions - Shear V2 Table:  9 of 9 records successfully read / Hinge Definitions - Torsion T Table:  9 of 9 records successfully read / Hinge Definitions - Moment M3 Table:  9 of 9 records successfully read / Hinge Definitions - Interacting M2M3 Table:  5 of 5 records successfully read / Hinge Definitions - Interacting PM2 Table:  15 of 15 records successfully read / Hinge Definitions - Interacting PM2M3 Table:  55 of 55 records successfully read / Hinge Definitions - Parametric - Concrete PM2M3 Table:  1 of 1 records successfully read / Hinge Definitions - Parametric - Steel PM2M3 Table:  1 of 1 records successfully read / *** Error Message 1 *** / Table name:  HINGE DEFINITIONS - FIBER PM3 / Field name:  MATERIAL STRESS-STRAIN CURVE / Record:  1 / Item SSC1 not recognized; default value assumed / *** Error Message 2 *** / Table name:  HINGE DEFINITIONS - FIBER PM3 / Field name:  MATERIAL STRESS-STRAIN CURVE / Record:  2 / Item SSC1 not recognized; default value assumed / Hinge Definitions - Fiber PM3 Table:  2 of 2 records successfully read / *** Error Message 3 *** / Table name:  HINGE DEFINITIONS - FIBER PM2M3 / Field name:  MATERIAL STRESS-STRAIN CURVE / Record:  1 / Item SSC1 not recognized; default value assumed / *** Error Message 4 *** / Table name:  HINGE DEFINITIONS - FIBER PM2M3 / Field name:  MATERIAL STRESS-STRAIN CURVE / Record:  2 / Item SSC1 not recognized; default value assumed / Hinge Definitions - Fiber PM2M3 Table:  2 of 2 records successfully read / Hinge Definitions - Force Controlled - Moment M3 Table:  1 of 1 records successfully read / Hinge Definitions - Force Controlled - Interacting PM2M3 Table:  1 of 1 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back from ETABS after save --
# Hinge Definitions - Moment M3
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  CPM-FH-M3,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1.5,4,6,,,,Pivot,10,10,0.7,0.7,0,,,,,,,,,,,,,,,,,,,,,,,,,,43ed5d68-92b9-41f0-aea9-fb61546dcbbf
  CPM-FH-M3,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-M3,,,,,C,1.3,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-M3,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-M3,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Axial P
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosForSF,SSPosDispSF,SSNegForSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  CPM-FH-P,Yes,No,No,Force-Displacement,A,0,0,Yes,No,,1,,,,,,,Drops to Zero,,,,0.003,0.012,0.015,,,,Degrading,,,,,,,,,,,,,,,,Yes,1,1,1,5,10,0,,,,,,,0,0,aba5f2f2-5cd2-4f78-9f69-020faad63792
  CPM-FH-P,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-P,,,,,C,1.1,0.02,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-P,,,,,D,0.2,0.02,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-P,,,,,E,0.2,0.04,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Torsion T
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,FDPosForSF,FDPosDispSF,SSPosDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  CPM-FH-T,Yes,No,No,Moment-Rotation,A,0,0,0.0001,1,,Drops to Zero,,,,2,4,6,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,32554792-cf4a-4a0c-8f5b-c083f220d07d
  CPM-FH-T,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-T,,,,,C,1.25,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-T,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-T,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Shear V2
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosForSF,SSPosDispSF,SSNegForSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  CPM-FH-V2,Yes,No,No,Force-Displacement,A,0,0,No,No,0.0001,1,,,,,,,Drops to Zero,,,,2,4,6,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,69fed2a6-1050-4d5b-b0f5-3447d102ab8a
  CPM-FH-V2,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-V2,,,,,C,1.25,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-V2,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-V2,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Interacting M2M3
  Name,FDType,MRSymType,AddBC,AddCD,NumAngles,MRAngle,MRCurveNum,MRPoint,Moment,Rotation,IO,LS,CP,BeyondE,SFType,UserSFRot,UserSFCur,LengthType,SSAbsLen,SSRelLen,IntSurfType,AxialForce,SymType,M2SF,M3SF,M2OverSF,M3OverSF,GUID
  CPM-FH-MM,Moment-Rotation,Circular,No,No,1,0,1,A,0,0,2,4,6,Drops to Zero,Yield,,,,,,ASCE 41-13,0,,,,,,a22249dd-eb73-481c-9791-fb2969b7a7fd
  CPM-FH-MM,,,,,,,1,B,1,0,,,,,,,,,,,,,,,,,,
  CPM-FH-MM,,,,,,,1,C,1.25,6,,,,,,,,,,,,,,,,,,
  CPM-FH-MM,,,,,,,1,D,0.2,6,,,,,,,,,,,,,,,,,,
  CPM-FH-MM,,,,,,,1,E,0.2,8,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Interacting PM2
  Name,FDType,IsMRSym,AddBC,AddCD,NumForces,NumAngles,MRForce,MRAngle,MRCurveNum,MRPoint,Moment,Rotation,IO,LS,CP,BeyondE,SFType,UserSFRot,UserSFCur,LengthType,SSAbsLen,SSRelLen,IntSurfType,AxLoadDisp,IsSymmetric,NumPoints,PSF,M2SF,POvSFFirst,M2OvSFFirst,POvSFLast,M2OvSFLast,Curve,Point,POverSF,M2OverSF,GUID
  CPM-FH-PM2,Moment-Rotation,Yes,No,No,3,1,-100,0,1,A,0,0,2,4,6,Drops to Zero,Yield,,,,,,ASCE 41-13,EPP,,,,,,,,,,,,,b86cc3b9-8f80-4ede-8314-6acb0c040302
  CPM-FH-PM2,,,,,,,0,,1,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,100,,1,C,1.25,6,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,1,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,1,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,2,A,0,0,2,4,6,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,2,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,2,C,1.25,6,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,2,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,2,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,3,A,0,0,2,4,6,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,3,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,3,C,1.25,6,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,3,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,
  CPM-FH-PM2,,,,,,,,,3,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Interacting PM2M3
  Name,FDType,MRSymType,AddBC,AddCD,NumForces,NumAngles,MRForce,MRAngle,MRCurveNum,MRPoint,Moment,Rotation,IO,LS,CP,BeyondE,SFType,UserSFRot,UserSFCur,LengthType,SSAbsLen,SSRelLen,IntSurfType,AxLoadDisp,SymType,NumCurves,NumPoints,PSF,M2SF,M3SF,POvSFFirst,M2OvSFFirst,M3OvSFFirst,POvSFLast,M2OvSFLast,M3OvSFLast,Curve,Point,POverSF,M2OverSF,M3OverSF,GUID
  CPM-FH-PMM,Moment-Rotation,Circular,No,No,1,1,0,0,1,A,0,0,2,4,6,Drops to Zero,Yield,,,,,,User,EPP,Double,5,11,0.001,0.0001,0.0001,-1,0,0,1,0,0,1,1,-1,0,0,337b19ab-d413-4fee-b79f-5d6f1e5cfc6b
  CPM-FH-PMM,,,,,,,,,1,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,1,2,-0.8,0.2,0,
  CPM-FH-PMM,,,,,,,,,1,C,1.25,6,,,,,,,,,,,,,,,,,,,,,,,,,1,3,-0.6,0.4,0,
  CPM-FH-PMM,,,,,,,,,1,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,1,4,-0.4,0.6,0,
  CPM-FH-PMM,,,,,,,,,1,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,1,5,-0.2,0.8,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,1,6,0,1,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,1,7,0.2,0.8,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,1,8,0.4,0.6,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,1,9,0.6,0.4,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,1,10,0.8,0.2,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,1,11,1,0,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,1,-1,0,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,2,-0.8,0.184776,0.076537,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,3,-0.6,0.369552,0.153073,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,4,-0.4,0.554328,0.22961,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,5,-0.2,0.739104,0.306147,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,6,0,0.92388,0.382683,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,7,0.2,0.739104,0.306147,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,8,0.4,0.554328,0.22961,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,9,0.6,0.369552,0.153073,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,10,0.8,0.184776,0.076537,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2,11,1,0,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,1,-1,0,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,2,-0.8,0.141421,0.141421,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,3,-0.6,0.282843,0.282843,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,4,-0.4,0.424264,0.424264,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,5,-0.2,0.565685,0.565685,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,6,0,0.707107,0.707107,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,7,0.2,0.565685,0.565685,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,8,0.4,0.424264,0.424264,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,9,0.6,0.282843,0.282843,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,10,0.8,0.141421,0.141421,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,3,11,1,0,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,1,-1,0,0,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,2,-0.8,0.076537,0.184776,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,3,-0.6,0.153073,0.369552,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,4,-0.4,0.22961,0.554328,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,5,-0.2,0.306147,0.739104,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,6,0,0.382683,0.92388,
  CPM-FH-PMM,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,4,7,0.2,0.306147,0.739104,
# Hinge Definitions - Parametric - Concrete PM2M3
  Name,FDType,LengthType,SSAbsLen,SSRelLen,UseYldForce,FSFTens,FSFComp,FSFBend2,FSFBend3,MRDSFTens,MRDSFComp,MRDSFBend2,MRDSFBend3,MCDSFTens,MCDSFComp,MCDSFBend2,MCDSFBend3,AlphaT2,AlphaC2,AlphaT3,AlphaC3,Beta,Gamma,ShapeType,IsStrLoss,FUOverB,FDOverBAx,FDOverBBend,AxFBal,DUTens,DUComp,DUBend2,DUBend3,DCBend2,DCBend3,DETens,DEComp,DEBend2,DEBend3,DOverCBend,DegOption,DegBEnergy,Deg1Bend2,Deg1Bend3,DegU1Energy,Deg2Bend2,Deg2Bend3,DegC2Energy,Deg3Bend2,Deg3Bend3,DegD3Energy,DegEEnergy,DefOption,PU,PL,VU,VL,IO,LS,CP,IOAtPUVU,LSAtPUVU,CPAtPUVU,IOAtPUVL,LSAtPUVL,CPAtPUVL,IOAtPLVU,LSAtPLVU,CPAtPLVU,IOAtPLVL,LSAtPLVL,CPAtPLVL,CapRatio,GUID
  CPM-FH-PC,Moment-Rotation,,,,Yes,,,,,1,1,1,1,,,,,2,2,2,2,1.1,1.4,EPP,No,,,,0.25,,,,,,,9,9,9,9,,None,,,,,,,,,,,,Independent of P and V,,,,,2,4,6,,,,,,,,,,,,,1,481dd3f0-d56b-4d51-9354-d63827030548
# Hinge Definitions - Parametric - Steel PM2M3
  Name,FDType,LengthType,SSAbsLen,SSRelLen,UseYldForce,FSFTens,FSFComp,FSFBend2,FSFBend3,UseYldDef,MRDSFTens,MRDSFComp,MRDSFBend2,MRDSFBend3,MCDSFTens,MCDSFComp,MCDSFBend2,MCDSFBend3,AlphaT2,AlphaC2,AlphaT3,AlphaC3,Beta,Gamma,ShapeType,StrLossType,PUOverSF,PLOverSF,FUOverB,FDOverBAxPU,FDOvBBendPU,FDOverBAxPL,FDOvBBendPL,DUTens,DUComp,DUBend2,DUBend3,DCBend2PU,DCBend3PU,DCBend2PL,DCBend3PL,DETens,DEComp,DEBend2,DEBend3,DOvCBendPU,DOvCBendPL,DegOption,DegBEnergy,Deg1Bend2,Deg1Bend3,DegU1Energy,Deg2Bend2,Deg2Bend3,DegC2Energy,Deg3Bend2,Deg3Bend3,DegD3Energy,DegEEnergy,DefOption,PU,PL,IO,LS,CP,IOAtPU,LSAtPU,CPAtPU,IOAtPL,LSAtPL,CPAtPL,CapRatio,GUID
  CPM-FH-PS,Moment-Rotation,,,,Yes,,,,,Yes,,,,,,,,,2,2,2,2,1.1,1.4,EPP,None,,,,,,,,,,,,,,,,9,9,9,9,,,None,,,,,,,,,,,,Independent of P,,,2,4,6,,,,,,,1,993a3bb3-1226-4ce0-99de-5f41db204781
# Hinge Definitions - Fiber PM3
  Name,Area,Coord2,Material,SSCurve,GUID
  CPM-FH-F3,0.0004,-0.2,4000Psi,,acd10751-22eb-4249-8f3c-7816ded9954a
  CPM-FH-F3,0.0004,0.2,4000Psi,,
# Hinge Definitions - Fiber PM2M3
  Name,FiberOpt,LengthType,SSAbsLen,SSRelLen,Area,Coord3,Coord2,Material,SSCurve,GUID
  CPM-FH-F23,User,Relative,,0.1,0.0004,-0.1,-0.2,4000Psi,,909f9551-633c-4a19-912a-d82b97e1b6ab
  CPM-FH-F23,,,,,0.0004,0.1,0.2,4000Psi,,
# Hinge Definitions - Force Controlled - Moment M3
  Name,IsSymmetric,MaxType,RatioPos,RatioNeg,ForcePos,ForceNeg,DropLoad,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,GUID
  CPM-FH-FC-M3,Yes,Proportion,1,,,,No,1,1,1,,,,ac330dc3-f356-4a88-9048-01f0d4b6fbf3
# Hinge Definitions - Force Controlled - Interacting PM2M3
  Name,CapFactor,DropLoad,IO,LS,CP,IntSurfType,AxLoadDisp,SymType,NumCurves,NumPoints,PSF,M2SF,M3SF,POvSFFirst,M2OvSFFirst,M3OvSFFirst,POvSFLast,M2OvSFLast,M3OvSFLast,Curve,Point,POverSF,M2OverSF,M3OverSF,GUID
  CPM-FH-FC-PMM,1,No,1,1,1,ASCE 41-13,EPP,,,,,,,,,,,,,,,,,,90c9164b-d2b7-4485-bca0-25720e93806d
