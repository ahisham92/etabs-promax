T	Hinge Definitions - Moment M3	Name	J-M3-BASE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-NODISP
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=No	FDPosDispSF=0.01	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-NOFORCE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=No	UseYldDispl=Yes	FDPosForSF=100	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-UNSYM
R	IsSymmetric=No	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-2	LSNeg=-4	CPNeg=-6	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.3	Displ=-9
R	Point=D-	Force=-0.3	Displ=-7
R	Point=C-	Force=-1.4	Displ=-7
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-KIN
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Kinematic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-TAKEDA
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Takeda	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-ADDBC
R	IsSymmetric=Yes	AddBC=Yes	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-ADDCD
R	IsSymmetric=Yes	AddBC=No	AddCD=Yes	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-BEYOND
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Is Extrapolated	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-SSREL
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.25	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M3	Name	J-M3-CURV
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Curvature	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Moment M2	Name	J-M2-BASE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Axial P	Name	J-P-BASE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Force-Displacement	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Shear V2	Name	J-V2-BASE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Force-Displacement	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Shear V3	Name	J-V3-BASE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Force-Displacement	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
T	Hinge Definitions - Torsion T	Name	J-T-BASE
R	IsSymmetric=Yes	AddBC=No	AddCD=No	FDType=Moment-Rotation	BeyondE=Drops To Zero	LengthType=Relative	SSRelLen=0.1	IOPos=1	LSPos=3	CPPos=5	IONeg=-1	LSNeg=-3	CPNeg=-5	HysType=Isotropic	UseYldForce=Yes	UseYldDispl=Yes	Point=E-	Force=-0.2	Displ=-8
R	Point=D-	Force=-0.2	Displ=-6
R	Point=C-	Force=-1.2	Displ=-6
R	Point=B-	Force=-1	Displ=0
R	Point=A	Force=0	Displ=0
R	Point=B	Force=1	Displ=0
R	Point=C	Force=1.2	Displ=6
R	Point=D	Force=0.2	Displ=6
R	Point=E	Force=0.2	Displ=8
