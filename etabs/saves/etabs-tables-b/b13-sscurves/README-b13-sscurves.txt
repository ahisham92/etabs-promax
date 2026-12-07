b13-sscurves, ETABS 23.2, 2026-12-04 ~21:35 Cairo. Copy of base\00-base.EDB, present units N, mm, C.
Done by API + tables: PropMaterial.SetMaterial("OTH2", 3 = Other) + SetMPIsotropic(OTH2, E 150000, U 0.3, A 1.17e-5);
then one ApplyEditedTables of Concrete Data (4000Psi SSCurveOpt "User Defined"), Steel Data (A992Fy50 "User Defined"),
Other Data (OTH2 Elastic) and User Stress-Strain Curves (PointID "A" on the zero point, others blank). 0 errors, 0 warnings.
Curves (strain, stress MPa): 4000Psi (-0.0035,-40)(-0.002,-38)(0,0)(0.0001,3)(0.0002,0.5); OTH2 (-0.002,-300)(0,0)(0.002,300);
A992Fy50 (-0.02,-400)(0,0)(0.002,400)(0.02,450).
.e2k finding: user curve STRAIN/STRESS are written NORMALISED, not as typed:
 - Steel: strain / (Fy/E) and stress / Fy (Fy 344.7379, E 199947.98: -0.02 -> -11.6, -400 -> -1.1603018).
 - Concrete: strain / (fc/E) and stress / fc (fc 27.579, E 24855.6: -0.0035 -> -3.154372, -40 -> -1.4503772).
 - Other: strain * E and stress as is (E 150000: -0.002 -> -300, stress -300 -> -300). This is why P0155's OTHER curve
   shows STRAIN 1 in the .e2k but 1/E in the table.
