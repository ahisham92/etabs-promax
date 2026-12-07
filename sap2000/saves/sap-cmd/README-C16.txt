C16-C17 - SAP2000 26.3, 2026-12-06 ~13:41 UTC (PC operator). Base: C15.sdb (D1 on joints 3 and 1, D2 on joint 1). All saves File.Save = 0.
C16: OpenFile 0; ConstraintDef.Delete("D1") = 0. GetNameList = 0 -> [D2].
     PointObj.GetConstraint joint 1 = 0, 1 constraint [D2]; joint 3 = 0, 0 constraints. Save 0.
C17: OpenFile 0; ConstraintDef.Delete("D2") = 0. GetNameList = 0 -> [D1].
     joint 1 = 0, 1 constraint [D1]; joint 3 = 0, 1 constraint [D1]. Save 0.
