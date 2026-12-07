Request X (reverse frame connectivity), ETABS 23.2, 2026-12-06 ~17:15 UTC. Fresh copies of V01-steel-angle.EDB, units 6.
Method: EditFrame.ChangeConnectivity(name, oldJ, oldI) (API swap of the two end points; ETABS 23.2 API has no separate Reverse call).
X01: beam 711 label B612 on LVL 02-TOC: label B612 only on that story, no distributed or point loads (216 beams on LVL 02-TOC; other candidate 712/B513).
X02: beam 1381 label B1 on LVL 02-TOC; B1 also on ST-00-GF-TOC (1290) and LVL 01-TOC (1472). Only 1381 reversed; labels stay B1 on all three; others unchanged. 1381 has no loads.
Log:
before 711 B612@LVL 02-TOC: I 2347 (4273) J 2348 (4277)
EditFrame.ChangeConnectivity(711, J, I) = 0
after 711 B612@LVL 02-TOC: I 2348 (4277) J 2347 (4273)
save 0 export 0
X02 open 0 units6 0
before 1290 B1@ST-00-GF-TOC: I 1956 (934) J 1831 (900)
before 1381 B1@LVL 02-TOC: I 1953 (934) J 1026 (900)
before 1472 B1@LVL 01-TOC: I 1955 (934) J 1829 (900)
EditFrame.ChangeConnectivity(1381, J, I) = 0
after 1290 B1@ST-00-GF-TOC: I 1956 (934) J 1831 (900)
after 1381 B1@LVL 02-TOC: I 1026 (900) J 1953 (934)
after 1472 B1@LVL 01-TOC: I 1955 (934) J 1829 (900)
save 0 export 0
