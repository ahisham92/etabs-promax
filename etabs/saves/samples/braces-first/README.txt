ETABS 23.2 first brace in 00-base (no braces). Each from a fresh copy of edits/00-base.EDB, SetPresentUnits(6) kN-m-C, FrameObj.AddByCoord, File.Save (writes .$et).
B01-brace-story1-to-story2: OpenFile=0 AddByCoord((0,0,3)->(6,0,6),COL400)=0 name=43 frames 42->43
  frame unique 43 label D1 story Story2 orientation 3 pt 2 1@Story1 (0,0,3) pt 22 4@Story2 (6,0,6)
  File.Save=0 $et exists=True
B02-brace-base-to-story1: OpenFile=0 AddByCoord((0,0,0)->(6,0,3),COL400)=0 name=43 frames 42->43
  frame unique 43 label D1 story Story1 orientation 3 pt 1 1@Base (0,0,0) pt 8 4@Story1 (6,0,3)
  File.Save=0 $et exists=True
