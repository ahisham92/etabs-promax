Request 14, ETABS 23.2, kN_m_C, base R00-resave-unchanged.EDB (fresh copy each)
R30-release-m2m3-both: OpenFile = 0; SetPresentUnits(6) = 0
  frame 711 = label B612 story LVL 02-TOC, points 2347-2348, section dummy, design orientation 2 (1 column, 2 beam, 3 brace)
  releases before: I 000000 J 000000
  FrameObj.SetReleases(711, I 000011, J 000011, 0s) = 0
  releases after: I 000011 J 000011
  File.Save = 0
R31-release-m2i: OpenFile = 0; SetPresentUnits(6) = 0
  frame 711 = label B612 story LVL 02-TOC, points 2347-2348, section dummy, design orientation 2 (1 column, 2 beam, 3 brace)
  releases before: I 000000 J 000000
  FrameObj.SetReleases(711, I 000010, J 000000, 0s) = 0
  releases after: I 000010 J 000000
  File.Save = 0
R32-vertical-brace: OpenFile = 0; SetPresentUnits(6) = 0
  Story.GetElevation(ROOF-TOC) = 0, z = 31.200000000000003
  section D900 exists: True
  FrameObj.AddByCoord((990,990,29.700000000000003),(990,990,31.200000000000003), D900) = 0, name 1722
  new frame unique name 1722, label C114, story ROOF-TOC, points 4788-4789, section D900, design orientation 1 (1 column, 2 beam, 3 brace, 4 null, 5 other)
  point 4788 label 830 story ROOF-TOC at 990,990,29.700000000000003
  point 4789 label 1027 story ROOF-TOC at 990,990,31.200000000000003
  File.Save = 0
