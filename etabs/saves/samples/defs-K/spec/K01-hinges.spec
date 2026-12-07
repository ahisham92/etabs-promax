T	Hinge Definitions - Moment M3	Name	K-M3-PIVOT
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops to Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Pivot	UseYldForce=Yes	UseYldDispl=Yes	PivotAlpha1=11	PivotAlpha2=12	PivotBeta1=0.71	PivotBeta2=0.72	PivotEta=0.3	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	K-M3-DEG
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops to Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Degrading	UseYldForce=Yes	UseYldDispl=Yes	DegSym=No	DegTensf0=1.1	DegTensf1=1.2	DegTensf2=1.3	DegTensx1=5.5	DegTensx2=10.5	DegTensADWF=0.11	DegCompf0=1.4	DegCompf1=1.5	DegCompf2=1.6	DegCompx1=6.5	DegCompx2=11.5	DegCompADWF=0.12	DegStiff=0.21	DegLargeSml=0.31	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Axial P	Name	K-P-DEG
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Force-Displacement	BeyondE=Drops to Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Degrading	UseYldForce=Yes	UseYldDispl=No	FDPosDispSF=0.02	DegSym=No	DegTensf0=1.1	DegTensf1=1.2	DegTensf2=1.3	DegTensx1=5.5	DegTensx2=10.5	DegTensADWF=0.11	DegCompf0=1.4	DegCompf1=1.5	DegCompf2=1.6	DegCompx1=6.5	DegCompx2=11.5	DegCompADWF=0.12	DegStiff=0.21	DegLargeSml=0.31	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	K-M3-CONC
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops to Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Concrete	UseYldForce=Yes	UseYldDispl=Yes	ConcreteFact=0.4	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	K-M3-BRB
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops to Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=BRB Hardening	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	K-M3-PIVOT-ETA0
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops to Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Pivot	UseYldForce=Yes	UseYldDispl=Yes	PivotAlpha1=10	PivotAlpha2=10	PivotBeta1=0.7	PivotBeta2=0.7	PivotEta=0	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
