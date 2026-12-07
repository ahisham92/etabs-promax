SAP2000 26.3, each from 00-base.sdb fresh, then LoadCases.StaticLinear.SetLoads, then File.Save. All return codes 0 (log.txt).
y001 SetLoads(DEAD, [DEAD 1, LIVE 0.5])  -> DEAD DesignType=Dead DesignAct=Non-Composite
y002 SetLoads(LIVE, [LIVE 1, DEAD 1])    -> LIVE DesignType=Dead DesignAct="Short-Term Composite"
y003 SetLoads(LIVE, [DEAD 1])            -> LIVE DesignType=Dead DesignAct=Non-Composite
y004 SetLoads(LIVE, [DEAD 0.5, LIVE 1])  -> LIVE DesignType=Dead DesignAct=Non-Composite
(values read from each .$2k LOAD CASE DEFINITIONS; base has LIVE DesignType=Live DesignAct="Short-Term Composite")
