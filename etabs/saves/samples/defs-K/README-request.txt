Batch K request (EDB writer thread, 2026-12-05 ~18:55 UTC). Fresh copy of 00-base.EDB (kN_m_C) for each file.

K01-hinges: spec/K01-hinges.spec through the table route as J01 (one apply). Hysteresis parameters with distinct values,
so each maps to one place in the record. For Concrete and BRB Hardening use the header's own keys; where ETABS wants
more keys than the spec gives, take its defaults and list them in the README.

K02-hinges-interacting: the Interacting PM2M3, Interacting M2M3, Interacting PM2, Parametric Concrete PM2M3, Parametric
Steel PM2M3, Fiber PM3/PM2M3 and Force Controlled M3 / PM2M3 hinges of I02 again (same rows as spec/I02-hinges.spec),
each twice: once as I02 (names K-*-A) and once with ONE value changed (names K-*-B: the first numeric value of the first
row that is not a point, e.g. a scale factor, +10%). README lists which value changed per hinge.

K03-dampers (ETABS's own form, NOT the table route: the table route turned C 10 into 1E+10 in I01): Define > Section
Properties > Link/Support Properties > Add New, (a) CPM-LDMP Damper - Exponential, U1 nonlinear, K 500 kN/m, C 10
kN-(s/m)^0.5, exponent 0.5, no fixed length; (b) CPM-LDMPF same with fixed length damper 4 m, extender E 4176000 kPa,
area 0.007 m2; (c) CPM-LBIL Damper - Bilinear U1, K 500, C 10, yielded C 2, force limit 50. Mass 0.01, weight 0.2.
Save, export .e2k, read back the link tables.

K04-trapezoids (ETABS's own form, as I10): Concrete Trapezoid sections, material 4000Psi: CPM-T1 600/400/300 (as I10),
CPM-T2 500/300/200, CPM-T3 800/400/250, CPM-T4 450/250/350 (bottom wider), CPM-T5 1000/600/300. Save, export .e2k,
and in the README the Summary row of each plus PropFrame.GetSectProps full-precision values (Area, As2, As3, J, I22,
I33, S, Z, R), as I10's README has them.
