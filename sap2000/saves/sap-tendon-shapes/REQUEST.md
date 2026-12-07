# SAP2000 26.3 tendon shapes (thread "Fix SAP2000 solids and tendons", 2026-12-06)
API or tables only, never close any SAP2000/ETABS window. Fresh copy of sap-cmd\base\P01.sdb / S00-26.sdb for each save.
Same method as sap-kinds-am T01/T02 (the 4 tendon tables: Connectivity - Tendon, Tendon Section Assignments,
Tendon Layout Data 01 - General MaxDiscLen=1.524, Tendon Layout Data 02 - Segments). Save .sdb + .$2k here, log.txt with return codes and import logs.
P01 uses tendon section TEN1 made as in sap-kind-abcm P01-B1 (A416Gr270); S00 uses 6T22(BEAM).
- P1 (P01): tendon TP1 from joint 2 to a new joint 6 m away level; segments START OF TENDON at joint 2, PARABOLA through a middle point 0.3 m lower, end at the far joint (log the exact segment rows SAP2000 shows after import).
- P2 (P01): tendon TS1 sloping: joint 2 to a new joint 6 m away in X and 1.5 m higher in Z, LINEAR.
- P3 (P01): tendon 3 points LINEAR (level, 9 m, a point every 3 m) so it is cut into more pieces.
- S1 (S00): parabola as P1, starting at joint 8240 (10.8,10.8,18.4) to (16.8,10.8,18.4), middle 0.3 m lower.
- S2 (S00): sloping from 8240 to (16.8,10.8,19.9) LINEAR.
