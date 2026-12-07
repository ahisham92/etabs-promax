Request 19 (R38, R39), ETABS 23.2, 2026-12-06 ~12:05 UTC. Each on a fresh copy of models/run-copy.EDB, units 6 (kN_m_C).

R38-floor-12-points: F57 @ LVL 02-TOC = area 1, D600, 12 points 921..932:
  921 181.8772 35.81012 | 922 181.7564 37.607216 | 923 180.03787 37.55321 | 924 178.50188 37.86507
  925 177.0879 38.527855 | 926 175.88342 39.494637 | 927 175.15329 40.47999 | 928 173.53531 39.64012
  929 174.57552 38.23632 | 930 176.12904 36.98938 | 931 177.93279 36.143887 | 932 179.88503 35.74752 (all z 11.4)
  AreaObj.Delete removes its lone points: 923,924,925,926 were gone after the delete.
  So AddByPoint with the old 12 names threw (first try, unsaved). Redone with AddByCoord on the same 12 coordinates
  in the same order: new area name 1, label F57, story LVL 02-TOC, points 921..932 (ETABS gave the 4 new points
  their old names back: lowest free). File.Save 0.

R39-delete-frame-restrained-end: 469 restrained joints; first with connectivity 1 (a frame) = joint 442, restraint 111111.
  Frame 333, label C350, story Tunnel ROOF, D900, points 442-443. FrameObj.Delete 0.
  After delete: joint 442 gone (restraint too) and joint 443 gone. File.Save 0.
