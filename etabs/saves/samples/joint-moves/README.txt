ETABS 23.2, fresh copy of edits/00-base.EDB, SetPresentUnits(6) kN-m-C.
M00 OpenFile=0
M00 FrameObj.AddByCoord((3,3,6)->(3,9,6),BM300x500)=0 name=43
M00 frame unique 43 label B13 story Story2; I=28 (label 10@Story2) (3,3,6); J=29 (label 11@Story2) (3,9,6)
M00 points 27 -> 29
M00 File.Save=0
M01 save-as from M00 (same open model)
M01 ChangeCoordinates_1 threw (The program's cEditPoint has no ChangeCoordinates_1 that takes these 5 values.); fallback EditGeneral.Move = 0
M01 frame 43 label B14 story Story2; I=29 (label 11@Story2) (3,9,6); J=28 (label 12@Story2) (3.25,3,6)
M01 points 29
M01 File.Save=0 $et M00=True M01=True
--- M02/M03: fresh copy of edits/00-base.EDB, SetPresentUnits(6)
M02 OpenFile=0
M02 beam unique 10 label B1@Story1; I=2 (label 1@Story1) (0,0,3) (also a column top); J=8 (label 4@Story1) (6,0,3)
M02 PointObj.AddCartesian(0.25,0,3)=0 new point 28 (label 10@Story1) (0.25,0,3)
M02 File.Save=0
M03 EditFrame.ChangeConnectivity(10,28,8)=0
M03 beam 10 label B1@Story1; I=28 (label 10@Story1) (0.25,0,3); J=8 (label 4@Story1) (6,0,3); old I 2 (label 1@Story1) (0,0,3)
M03 File.Save=0 $et M02=True M03=True
