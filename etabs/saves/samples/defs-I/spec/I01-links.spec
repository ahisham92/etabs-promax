T	Link Property Definitions - Linear	Name	CPM-LLIN
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=linear	U1Status=Active	U2Status=Active	U3Status=Inactive	R1Status=Inactive	R2Status=Inactive	R3Status=Fixed	StiffU1=1000	StiffU1U2=30	StiffU2=500	DampU1=2	DampU2=0	DJ2=0.5
T	Link Property Definitions - Acceptance Criteria - Force	Name	CPM-LLIN
R	Symmetric=No	F1=Yes	F2=No	F3=No	M1=No	M2=No	M3=No	IOPosF1=10	LSPosF1=20	CPPosF1=30	IONegF1=11	LSNegF1=21	CPNegF1=31
T	Link Property Definitions - Multilinear - Elastic	Name	CPM-LMLE
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=mle	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=100	TransCE=0	TransPoint=1	Displ=-10	Force=-1
R	Direction=U1	TransPoint=2	Displ=-1	Force=-1
R	Direction=U1	TransPoint=3	Displ=0	Force=0
R	Direction=U1	TransPoint=4	Displ=1	Force=1
R	Direction=U1	TransPoint=5	Displ=10	Force=1
T	Link Property Definitions - Damper - Exponential	Name	CPM-LDMP
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=damper	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=0	TransCE=0	TransK=500	TransC=10	TransCExp=0.5	FLDamper=Yes	FLDLength=4	FDLModulus=4176000	FDLArea=0.007
T	Link Property Definitions - Gap	Name	CPM-LGAP
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=gap	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=0	TransCE=0	TransK=1000	TransOpen=0.04
T	Link Property Definitions - Hook	Name	CPM-LHOOK
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=hook	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=0	TransCE=0	TransK=1000	TransOpen=0.04
T	Link Property Definitions - Plastic Wen	Name	CPM-LWEN
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=wen	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=0	TransCE=0	TransK=1000	TransYield=50	TransRatio=0.05	TransExp=2
T	Link Property Definitions - Isolator - Rubber	Name	CPM-LRUB
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=rubber	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=10000	TransCE=0
R	Direction=U2	Fixed=No	TransKE=50	TransCE=0	DJ=0	TransK=100	TransYield=10	TransRatio=0.1
T	Link Property Definitions - Isolator - Friction	Name	CPM-LFRI
R	Mass=0.01	Weight=0.2	RotInert1=0	RotInert2=0	RotInert3=0	DefLength=1	DefArea=1	PDM2I=0.25	PDM2J=0.25	PDM3I=0	PDM3J=0	StiffDFact=1	Notes=friction	StiffLOpt=Effective from Zero	StiffDOpt=Initial	Direction=U1	Fixed=No	TransKE=10000	TransCE=0	TransK=10000	TransC=0
R	Direction=U2	Fixed=No	TransKE=50	TransCE=0	DJ=0	TransK=1000	Slow=0.03	Fast=0.06	Rate=1	Radius=6
