=== J01-hinges (fresh copy of 00-base.EDB, kN_m_C; each hinge table set once with all its rows with SetTableForEditingArray, every other non-empty Hinge Definitions table resent unchanged, then ONE ApplyEditedTables) ===
NOTE: spec value BeyondE=Is Extrapolated was refused on the first run ('Item Is Extrapolated not recognized; record skipped'); ETABS's own text is 'Extrapolated' (tested), so this run sends that.
TABLE Hinge Definitions - Moment M3 | Name=J-M3-BASE | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-NODISP | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-NOFORCE | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-UNSYM | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-KIN | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-TAKEDA | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-ADDBC | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-ADDCD | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-BEYOND | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-SSREL | 9 row(s) added
TABLE Hinge Definitions - Moment M3 | Name=J-M3-CURV | 9 row(s) added
TABLE Hinge Definitions - Moment M2 | Name=J-M2-BASE | 9 row(s) added
TABLE Hinge Definitions - Axial P | Name=J-P-BASE | 9 row(s) added
TABLE Hinge Definitions - Shear V2 | Name=J-V2-BASE | 9 row(s) added
TABLE Hinge Definitions - Shear V3 | Name=J-V3-BASE | 9 row(s) added
TABLE Hinge Definitions - Torsion T | Name=J-T-BASE | 9 row(s) added | not in editing header, dropped: UseYldForce,UseYldDispl
SET Hinge Definitions - Moment M3: 99 rows, Set 0
SET Hinge Definitions - Moment M2: 9 rows, Set 0
SET Hinge Definitions - Axial P: 9 rows, Set 0
SET Hinge Definitions - Shear V2: 9 rows, Set 0
SET Hinge Definitions - Shear V3: 9 rows, Set 0
SET Hinge Definitions - Torsion T: 9 rows, Set 0
resent unchanged: 
Apply 0 fatal 0 errors 0 warnings 0 log: Hinge Definitions - Axial P Table:  9 of 9 records successfully read / Hinge Definitions - Shear V2 Table:  9 of 9 records successfully read / Hinge Definitions - Shear V3 Table:  9 of 9 records successfully read / Hinge Definitions - Torsion T Table:  9 of 9 records successfully read / Hinge Definitions - Moment M2 Table:  9 of 9 records successfully read / Hinge Definitions - Moment M3 Table:  99 of 99 records successfully read / Hinge Definitions - Axial P Table:  9 of 9 records successfully read / Hinge Definitions - Shear V2 Table:  9 of 9 records successfully read / Hinge Definitions - Shear V3 Table:  9 of 9 records successfully read / Hinge Definitions - Torsion T Table:  9 of 9 records successfully read / Hinge Definitions - Moment M2 Table:  9 of 9 records successfully read / Hinge Definitions - Moment M3 Table:  99 of 99 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back from ETABS after save --
# Hinge Definitions - Moment M3 / J-M3-BASE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-BASE,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,f9c25173-0f13-4dfc-b0f1-bef5310d5b51
  J-M3-BASE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-BASE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-BASE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-BASE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-NODISP
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-NODISP,Yes,No,No,Moment-Rotation,A,0,0,Yes,No,,0.01,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,f8462bc4-16ea-445a-a5d5-d53cc42ed87d
  J-M3-NODISP,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-NODISP,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-NODISP,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-NODISP,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-NOFORCE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-NOFORCE,Yes,No,No,Moment-Rotation,A,0,0,No,Yes,100,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,8e8167b6-899d-4a6f-b910-1477f1e189db
  J-M3-NOFORCE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-NOFORCE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-NOFORCE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-NOFORCE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-UNSYM
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-UNSYM,No,No,No,Moment-Rotation,E-,-0.3,-9,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,-2,-4,-6,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,a6e95540-e634-4109-9743-8da2124b676a
  J-M3-UNSYM,,,,,D-,-0.3,-7,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,C-,-1.4,-7,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,B-,-1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,A,0,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-UNSYM,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-KIN
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-KIN,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Kinematic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,f57668a1-83ad-4b9b-854a-774ba1358676
  J-M3-KIN,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-KIN,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-KIN,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-KIN,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-TAKEDA
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-TAKEDA,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Takeda,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,d1c44f4f-5891-4ba1-a03d-f0309daa9e1d
  J-M3-TAKEDA,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-TAKEDA,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-TAKEDA,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-TAKEDA,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-ADDBC
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-ADDBC,Yes,Yes,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,88cdfaa8-bc5f-49e2-83b6-236ffa0b335c
  J-M3-ADDBC,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDBC,,,,,BC,1.125,3,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDBC,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDBC,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDBC,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-ADDCD
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-ADDCD,Yes,No,Yes,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2eeb1e23-fce1-4c86-8a33-d6703ec4b41b
  J-M3-ADDCD,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDCD,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDCD,,,,,CD,0.725,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDCD,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-ADDCD,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-BEYOND
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-BEYOND,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Extrapolated,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,bbe7dcdf-53d7-47f9-b149-2308f280e0a0
  J-M3-BEYOND,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-BEYOND,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-BEYOND,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-BEYOND,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-SSREL
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-SSREL,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,7ba84a27-e6f8-4945-988d-0e9ce03d6d5d
  J-M3-SSREL,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-SSREL,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-SSREL,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-SSREL,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M3 / J-M3-CURV
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M3-CURV,Yes,No,No,Moment-Curvature,A,0,0,Yes,Yes,,,,,,,Drops to Zero,Relative,,0.1,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,ac8dc933-ac35-4b5c-99b9-3ae4b19e39bd
  J-M3-CURV,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-CURV,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-CURV,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M3-CURV,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Moment M2 / J-M2-BASE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosDispSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-M2-BASE,Yes,No,No,Moment-Rotation,A,0,0,Yes,Yes,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,5c8e0207-108b-4b34-9411-9dc00cc20dc4
  J-M2-BASE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M2-BASE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M2-BASE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-M2-BASE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Axial P / J-P-BASE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosForSF,SSPosDispSF,SSNegForSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-P-BASE,Yes,No,No,Force-Displacement,A,0,0,Yes,Yes,,,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,ab5924f7-c8d2-4660-8325-029e26110866
  J-P-BASE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-P-BASE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-P-BASE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-P-BASE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Shear V2 / J-V2-BASE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosForSF,SSPosDispSF,SSNegForSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-V2-BASE,Yes,No,No,Force-Displacement,A,0,0,Yes,Yes,,,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,2c65582c-b452-4007-9142-d4140d5050f7
  J-V2-BASE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-V2-BASE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-V2-BASE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-V2-BASE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Shear V3 / J-V3-BASE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,UseYldForce,UseYldDispl,FDPosForSF,FDPosDispSF,FDNegForSF,FDNegDispSF,SSPosForSF,SSPosDispSF,SSNegForSF,SSNegDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-V3-BASE,Yes,No,No,Force-Displacement,A,0,0,Yes,Yes,,,,,,,,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,8239b554-b54a-471b-84a5-f2c0bc70f069
  J-V3-BASE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-V3-BASE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-V3-BASE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-V3-BASE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
# Hinge Definitions - Torsion T / J-T-BASE
  Name,IsSymmetric,AddBC,AddCD,FDType,Point,Force,Displ,FDPosForSF,FDPosDispSF,SSPosDispSF,BeyondE,LengthType,SSAbsLen,SSRelLen,IOPos,LSPos,CPPos,IONeg,LSNeg,CPNeg,HysType,PivotAlpha1,PivotAlpha2,PivotBeta1,PivotBeta2,PivotEta,ConcreteFact,BRBSym,BRBTensHF,BRBTensMPD,BRBTensAPD,BRBTensPro,BRBCompHF,BRBCompMPD,BRBCompAPD,BRBCompPro,DegSym,DegTensf0,DegTensf1,DegTensf2,DegTensx1,DegTensx2,DegTensADWF,DegCompf0,DegCompf1,DegCompf2,DegCompx1,DegCompx2,DegCompADWF,DegStiff,DegLargeSml,GUID
  J-T-BASE,Yes,No,No,Moment-Rotation,A,0,0,9.999999999999997E-07,1,,Drops to Zero,,,,1,3,5,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,107ccb7c-70d0-4daa-a657-f4962aa80b6a
  J-T-BASE,,,,,B,1,0,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-T-BASE,,,,,C,1.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-T-BASE,,,,,D,0.2,6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
  J-T-BASE,,,,,E,0.2,8,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,
