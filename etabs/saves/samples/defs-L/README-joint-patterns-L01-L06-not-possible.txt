Joint patterns (targets-patterns request L01-L06), PC operator, 2026-12-05 ~20:46 UTC: ETABS Plus 23.2 has no joint patterns.
- Define menu: no Joint Patterns item (field/reference-forms/etabs/etabs-23.2-define-menu-2026-12-05.jpg).
- Assign > Joint: only Restraints, Springs, Diaphragms, Panel Zone, Additional Mass and Joint Floor Meshing Options; no Joint Patterns (field/reference-forms/etabs/etabs-23.2-assign-joint-menu-2026-12-05.jpg).
- API: no PatternDef set or list methods and no PointObj pattern setter; only PointElm.GetPatternValue exists. No table holds them either.
So L01-L06 cannot be saved by ETABS 23.2. (Joint patterns are a SAP2000 feature.) L07 (inactive displacement target) was saved: see README-L07-disp-target-off.txt.
