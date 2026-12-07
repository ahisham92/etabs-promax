SAP2000 26.3 material saves, each from 00-base.sdb (patterns DEAD, LIVE; cases DEAD, MODAL, LIVE; combo COMB1;
base already holds A992Fy50 and 4000Psi, so SAP2000 named those two adds A992Fy50-1 and 4000Psi-1).
Each mNNN = .sdb + the .$2k SAP2000 wrote on Save. Return codes and names SAP2000 gave back: log-a.txt (Part A), log-b.txt (Part B).
Part A m001-m007: PropMaterial.SetMaterial(U_<type>, type) for Steel, Concrete, NoDesign, Aluminum, ColdFormed, Rebar, Tendon.
Part B m010-m041: PropMaterial.AddMaterial(ref name, type, region, standard, grade, "").
 US m010-m019, m024; Europe m020-m023, m025-m032; India m033-m035; China m036-m038; Canada m039-m041.
 log-b.txt also lists REFUSED tries (wrong standard/grade strings, ret=1) before the exact library names were read.
No United Kingdom library in SAP2000 26.3 (no CSiMaterialLibraryUnitedKingdom.xml). Europe library has no rebar or tendon.
library-xml/: SAP2000 26.3's own Property Libraries\CSiMaterialLibrary*.xml (+ .xsd), copied read-only from Program Files:
 the exact region / standard / grade strings and every library value SAP2000 fills in.
