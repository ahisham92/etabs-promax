T	Hinge Definitions - Interacting M2M3	Name	K-MM-A
R	FDType=Moment-Rotation	AddBC=No	AddCD=No	BeyondE=Drops To Zero	SFType=Yield Rotation	LengthType=Relative	SSRelLen=0.1	IntSurfType=ASCE 41-13	MRSymType=Circular	AxialForce=0	SymType=Doubly Symmetric	M2SF=0.0001	M3SF=0.0001	NumAngles=1	MRAngle=0	MRCurveNum=1	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	IO=2	LS=4	CP=6
R	MRCurveNum=1	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6
R	MRCurveNum=1	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6
R	MRCurveNum=1	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8
T	Hinge Definitions - Interacting M2M3	Name	K-MM-B
R	FDType=Moment-Rotation	AddBC=No	AddCD=No	BeyondE=Drops To Zero	SFType=Yield Rotation	LengthType=Relative	SSRelLen=0.11	IntSurfType=ASCE 41-13	MRSymType=Circular	AxialForce=0	SymType=Doubly Symmetric	M2SF=0.0001	M3SF=0.0001	NumAngles=1	MRAngle=0	MRCurveNum=1	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	IO=2	LS=4	CP=6
R	MRCurveNum=1	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6
R	MRCurveNum=1	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6
R	MRCurveNum=1	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8
T	Hinge Definitions - Interacting PM2	Name	K-PM2-A
R	FDType=Moment-Rotation	AddBC=No	AddCD=No	BeyondE=Drops To Zero	SFType=Yield Rotation	LengthType=Relative	SSRelLen=0.1	IntSurfType=ASCE 41-13	IsMRSym=Yes	AxLoadDisp=Elastic-Perfectly Plastic	IsSymmetric=Yes	NumPoints=11	PSF=0.001	M2SF=0.0001	POvSFFirst=-1	POvSFLast=1	M2OvSFFirst=0	M2OvSFLast=0	NumAngles=1	NumForces=3	MRForce=-100	MRAngle=0	MRCurveNum=1	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=-100	IO=2	LS=4	CP=6
R	MRForce=0	MRCurveNum=1	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=-100
R	MRForce=100	MRCurveNum=1	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=-100
R	MRCurveNum=1	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=-100
R	MRCurveNum=1	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=-100
R	MRCurveNum=2	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=0	IO=2	LS=4	CP=6
R	MRCurveNum=2	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=0
R	MRCurveNum=2	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=0
R	MRCurveNum=2	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=0
R	MRCurveNum=2	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=0
R	MRCurveNum=3	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=100	IO=2	LS=4	CP=6
R	MRCurveNum=3	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=100
R	MRCurveNum=3	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=100
R	MRCurveNum=3	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=100
R	MRCurveNum=3	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=100
T	Hinge Definitions - Interacting PM2	Name	K-PM2-B
R	FDType=Moment-Rotation	AddBC=No	AddCD=No	BeyondE=Drops To Zero	SFType=Yield Rotation	LengthType=Relative	SSRelLen=0.11	IntSurfType=ASCE 41-13	IsMRSym=Yes	AxLoadDisp=Elastic-Perfectly Plastic	IsSymmetric=Yes	NumPoints=11	PSF=0.001	M2SF=0.0001	POvSFFirst=-1	POvSFLast=1	M2OvSFFirst=0	M2OvSFLast=0	NumAngles=1	NumForces=3	MRForce=-100	MRAngle=0	MRCurveNum=1	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=-100	IO=2	LS=4	CP=6
R	MRForce=0	MRCurveNum=1	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=-100
R	MRForce=100	MRCurveNum=1	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=-100
R	MRCurveNum=1	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=-100
R	MRCurveNum=1	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=-100
R	MRCurveNum=2	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=0	IO=2	LS=4	CP=6
R	MRCurveNum=2	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=0
R	MRCurveNum=2	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=0
R	MRCurveNum=2	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=0
R	MRCurveNum=2	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=0
R	MRCurveNum=3	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=100	IO=2	LS=4	CP=6
R	MRCurveNum=3	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=100
R	MRCurveNum=3	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=100
R	MRCurveNum=3	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=100
R	MRCurveNum=3	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=100
T	Hinge Definitions - Interacting PM2M3	Name	K-PMM-A
R	FDType=Moment-Rotation	AddBC=No	AddCD=No	BeyondE=Drops To Zero	SFType=Yield Rotation	LengthType=Relative	SSRelLen=0.1	IntSurfType=User Definition	MRSymType=Circular	AxLoadDisp=Elastic-Perfectly Plastic	SymType=Doubly Symmetric	NumCurves=5	NumPoints=11	PSF=0.001	M2SF=0.0001	M3SF=0.0001	POvSFFirst=-1	POvSFLast=1	M2OvSFFirst=0	M2OvSFLast=0	M3OvSFFirst=0	M3OvSFLast=0	NumAngles=1	NumForces=1	MRForce=0	MRAngle=0	MRCurveNum=1	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=0	IO=2	LS=4	CP=6	Point=1	Curve=1	POverSF=-1	M2OverSF=0	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=0	Point=2	Curve=1	POverSF=-0.8	M2OverSF=0.2	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=0	Point=3	Curve=1	POverSF=-0.6	M2OverSF=0.4	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=0	Point=4	Curve=1	POverSF=-0.4	M2OverSF=0.6	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=0	Point=5	Curve=1	POverSF=-0.2	M2OverSF=0.8	M3OverSF=0
R	Point=6	Curve=1	POverSF=0	M2OverSF=1	M3OverSF=0
R	Point=7	Curve=1	POverSF=0.2	M2OverSF=0.8	M3OverSF=0
R	Point=8	Curve=1	POverSF=0.4	M2OverSF=0.6	M3OverSF=0
R	Point=9	Curve=1	POverSF=0.6	M2OverSF=0.4	M3OverSF=0
R	Point=10	Curve=1	POverSF=0.8	M2OverSF=0.2	M3OverSF=0
R	Point=11	Curve=1	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=2	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=2	POverSF=-0.8	M2OverSF=0.184776	M3OverSF=0.076537
R	Point=3	Curve=2	POverSF=-0.6	M2OverSF=0.369552	M3OverSF=0.153073
R	Point=4	Curve=2	POverSF=-0.4	M2OverSF=0.554328	M3OverSF=0.22961
R	Point=5	Curve=2	POverSF=-0.2	M2OverSF=0.739104	M3OverSF=0.306147
R	Point=6	Curve=2	POverSF=0	M2OverSF=0.92388	M3OverSF=0.382683
R	Point=7	Curve=2	POverSF=0.2	M2OverSF=0.739104	M3OverSF=0.306147
R	Point=8	Curve=2	POverSF=0.4	M2OverSF=0.554328	M3OverSF=0.22961
R	Point=9	Curve=2	POverSF=0.6	M2OverSF=0.369552	M3OverSF=0.153073
R	Point=10	Curve=2	POverSF=0.8	M2OverSF=0.184776	M3OverSF=0.076537
R	Point=11	Curve=2	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=3	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=3	POverSF=-0.8	M2OverSF=0.141421	M3OverSF=0.141421
R	Point=3	Curve=3	POverSF=-0.6	M2OverSF=0.282843	M3OverSF=0.282843
R	Point=4	Curve=3	POverSF=-0.4	M2OverSF=0.424264	M3OverSF=0.424264
R	Point=5	Curve=3	POverSF=-0.2	M2OverSF=0.565685	M3OverSF=0.565685
R	Point=6	Curve=3	POverSF=0	M2OverSF=0.707107	M3OverSF=0.707107
R	Point=7	Curve=3	POverSF=0.2	M2OverSF=0.565685	M3OverSF=0.565685
R	Point=8	Curve=3	POverSF=0.4	M2OverSF=0.424264	M3OverSF=0.424264
R	Point=9	Curve=3	POverSF=0.6	M2OverSF=0.282843	M3OverSF=0.282843
R	Point=10	Curve=3	POverSF=0.8	M2OverSF=0.141421	M3OverSF=0.141421
R	Point=11	Curve=3	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=4	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=4	POverSF=-0.8	M2OverSF=0.076537	M3OverSF=0.184776
R	Point=3	Curve=4	POverSF=-0.6	M2OverSF=0.153073	M3OverSF=0.369552
R	Point=4	Curve=4	POverSF=-0.4	M2OverSF=0.22961	M3OverSF=0.554328
R	Point=5	Curve=4	POverSF=-0.2	M2OverSF=0.306147	M3OverSF=0.739104
R	Point=6	Curve=4	POverSF=0	M2OverSF=0.382683	M3OverSF=0.92388
R	Point=7	Curve=4	POverSF=0.2	M2OverSF=0.306147	M3OverSF=0.739104
R	Point=8	Curve=4	POverSF=0.4	M2OverSF=0.22961	M3OverSF=0.554328
R	Point=9	Curve=4	POverSF=0.6	M2OverSF=0.153073	M3OverSF=0.369552
R	Point=10	Curve=4	POverSF=0.8	M2OverSF=0.076537	M3OverSF=0.184776
R	Point=11	Curve=4	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=5	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=5	POverSF=-0.8	M2OverSF=0	M3OverSF=0.2
R	Point=3	Curve=5	POverSF=-0.6	M2OverSF=0	M3OverSF=0.4
R	Point=4	Curve=5	POverSF=-0.4	M2OverSF=0	M3OverSF=0.6
R	Point=5	Curve=5	POverSF=-0.2	M2OverSF=0	M3OverSF=0.8
R	Point=6	Curve=5	POverSF=0	M2OverSF=0	M3OverSF=1
R	Point=7	Curve=5	POverSF=0.2	M2OverSF=0	M3OverSF=0.8
R	Point=8	Curve=5	POverSF=0.4	M2OverSF=0	M3OverSF=0.6
R	Point=9	Curve=5	POverSF=0.6	M2OverSF=0	M3OverSF=0.4
R	Point=10	Curve=5	POverSF=0.8	M2OverSF=0	M3OverSF=0.2
R	Point=11	Curve=5	POverSF=1	M2OverSF=0	M3OverSF=0
T	Hinge Definitions - Interacting PM2M3	Name	K-PMM-B
R	FDType=Moment-Rotation	AddBC=No	AddCD=No	BeyondE=Drops To Zero	SFType=Yield Rotation	LengthType=Relative	SSRelLen=0.11	IntSurfType=User Definition	MRSymType=Circular	AxLoadDisp=Elastic-Perfectly Plastic	SymType=Doubly Symmetric	NumCurves=5	NumPoints=11	PSF=0.001	M2SF=0.0001	M3SF=0.0001	POvSFFirst=-1	POvSFLast=1	M2OvSFFirst=0	M2OvSFLast=0	M3OvSFFirst=0	M3OvSFLast=0	NumAngles=1	NumForces=1	MRForce=0	MRAngle=0	MRCurveNum=1	CurveAngle=0	MRPoint=A	Moment=0	Rotation=0	CurveForce=0	IO=2	LS=4	CP=6	Point=1	Curve=1	POverSF=-1	M2OverSF=0	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=B	Moment=1	Rotation=0	CurveForce=0	Point=2	Curve=1	POverSF=-0.8	M2OverSF=0.2	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=C	Moment=1.25	Rotation=6	CurveForce=0	Point=3	Curve=1	POverSF=-0.6	M2OverSF=0.4	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=D	Moment=0.2	Rotation=6	CurveForce=0	Point=4	Curve=1	POverSF=-0.4	M2OverSF=0.6	M3OverSF=0
R	MRCurveNum=1	CurveAngle=0	MRPoint=E	Moment=0.2	Rotation=8	CurveForce=0	Point=5	Curve=1	POverSF=-0.2	M2OverSF=0.8	M3OverSF=0
R	Point=6	Curve=1	POverSF=0	M2OverSF=1	M3OverSF=0
R	Point=7	Curve=1	POverSF=0.2	M2OverSF=0.8	M3OverSF=0
R	Point=8	Curve=1	POverSF=0.4	M2OverSF=0.6	M3OverSF=0
R	Point=9	Curve=1	POverSF=0.6	M2OverSF=0.4	M3OverSF=0
R	Point=10	Curve=1	POverSF=0.8	M2OverSF=0.2	M3OverSF=0
R	Point=11	Curve=1	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=2	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=2	POverSF=-0.8	M2OverSF=0.184776	M3OverSF=0.076537
R	Point=3	Curve=2	POverSF=-0.6	M2OverSF=0.369552	M3OverSF=0.153073
R	Point=4	Curve=2	POverSF=-0.4	M2OverSF=0.554328	M3OverSF=0.22961
R	Point=5	Curve=2	POverSF=-0.2	M2OverSF=0.739104	M3OverSF=0.306147
R	Point=6	Curve=2	POverSF=0	M2OverSF=0.92388	M3OverSF=0.382683
R	Point=7	Curve=2	POverSF=0.2	M2OverSF=0.739104	M3OverSF=0.306147
R	Point=8	Curve=2	POverSF=0.4	M2OverSF=0.554328	M3OverSF=0.22961
R	Point=9	Curve=2	POverSF=0.6	M2OverSF=0.369552	M3OverSF=0.153073
R	Point=10	Curve=2	POverSF=0.8	M2OverSF=0.184776	M3OverSF=0.076537
R	Point=11	Curve=2	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=3	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=3	POverSF=-0.8	M2OverSF=0.141421	M3OverSF=0.141421
R	Point=3	Curve=3	POverSF=-0.6	M2OverSF=0.282843	M3OverSF=0.282843
R	Point=4	Curve=3	POverSF=-0.4	M2OverSF=0.424264	M3OverSF=0.424264
R	Point=5	Curve=3	POverSF=-0.2	M2OverSF=0.565685	M3OverSF=0.565685
R	Point=6	Curve=3	POverSF=0	M2OverSF=0.707107	M3OverSF=0.707107
R	Point=7	Curve=3	POverSF=0.2	M2OverSF=0.565685	M3OverSF=0.565685
R	Point=8	Curve=3	POverSF=0.4	M2OverSF=0.424264	M3OverSF=0.424264
R	Point=9	Curve=3	POverSF=0.6	M2OverSF=0.282843	M3OverSF=0.282843
R	Point=10	Curve=3	POverSF=0.8	M2OverSF=0.141421	M3OverSF=0.141421
R	Point=11	Curve=3	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=4	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=4	POverSF=-0.8	M2OverSF=0.076537	M3OverSF=0.184776
R	Point=3	Curve=4	POverSF=-0.6	M2OverSF=0.153073	M3OverSF=0.369552
R	Point=4	Curve=4	POverSF=-0.4	M2OverSF=0.22961	M3OverSF=0.554328
R	Point=5	Curve=4	POverSF=-0.2	M2OverSF=0.306147	M3OverSF=0.739104
R	Point=6	Curve=4	POverSF=0	M2OverSF=0.382683	M3OverSF=0.92388
R	Point=7	Curve=4	POverSF=0.2	M2OverSF=0.306147	M3OverSF=0.739104
R	Point=8	Curve=4	POverSF=0.4	M2OverSF=0.22961	M3OverSF=0.554328
R	Point=9	Curve=4	POverSF=0.6	M2OverSF=0.153073	M3OverSF=0.369552
R	Point=10	Curve=4	POverSF=0.8	M2OverSF=0.076537	M3OverSF=0.184776
R	Point=11	Curve=4	POverSF=1	M2OverSF=0	M3OverSF=0
R	Point=1	Curve=5	POverSF=-1	M2OverSF=0	M3OverSF=0
R	Point=2	Curve=5	POverSF=-0.8	M2OverSF=0	M3OverSF=0.2
R	Point=3	Curve=5	POverSF=-0.6	M2OverSF=0	M3OverSF=0.4
R	Point=4	Curve=5	POverSF=-0.4	M2OverSF=0	M3OverSF=0.6
R	Point=5	Curve=5	POverSF=-0.2	M2OverSF=0	M3OverSF=0.8
R	Point=6	Curve=5	POverSF=0	M2OverSF=0	M3OverSF=1
R	Point=7	Curve=5	POverSF=0.2	M2OverSF=0	M3OverSF=0.8
R	Point=8	Curve=5	POverSF=0.4	M2OverSF=0	M3OverSF=0.6
R	Point=9	Curve=5	POverSF=0.6	M2OverSF=0	M3OverSF=0.4
R	Point=10	Curve=5	POverSF=0.8	M2OverSF=0	M3OverSF=0.2
R	Point=11	Curve=5	POverSF=1	M2OverSF=0	M3OverSF=0
T	Hinge Definitions - Parametric - Concrete PM2M3	Name	K-PC-A
R	FDType=Moment-Rotation	LengthType=Relative	SSRelLen=0.1	UseYldForce=Yes	MRDSFTens=1	MRDSFComp=1	MRDSFBend2=1	MRDSFBend3=1	AlphaT2=2	AlphaC2=2	AlphaT3=2	AlphaC3=2	Beta=1.1	Gamma=1.4	ShapeType=Elastic Perfectly Plastic	FUOverB=1.5	DUTens=1.2	DUComp=1.2	DUBend2=1.2	DUBend3=1.2	DETens=9	DEComp=9	DEBend2=9	DEBend3=9	DegOption=None	DegBEnergy=1	Deg1Bend2=3	Deg1Bend3=3	DegU1Energy=1	Deg2Bend2=5	Deg2Bend3=5	DegC2Energy=1	Deg3Bend2=7	Deg3Bend3=7	DegD3Energy=1	DegEEnergy=1	DefOption=Independent	PU=50	PL=10	IO=2	LS=4	CP=6	CapRatio=1	IsStrLoss=No	AxFBal=0.25	FDOverBAx=0.6	FDOverBBend=0.2	DCBend2=1.5	DCBend3=1.5	DOverCBend=1.5	VU=50	VL=10	IOAtPUVU=2	LSAtPUVU=4	CPAtPUVU=6	IOAtPUVL=2	LSAtPUVL=4	CPAtPUVL=6	IOAtPLVU=2	LSAtPLVU=4	CPAtPLVU=6	IOAtPLVL=2	LSAtPLVL=4	CPAtPLVL=6
T	Hinge Definitions - Parametric - Concrete PM2M3	Name	K-PC-B
R	FDType=Moment-Rotation	LengthType=Relative	SSRelLen=0.11	UseYldForce=Yes	MRDSFTens=1	MRDSFComp=1	MRDSFBend2=1	MRDSFBend3=1	AlphaT2=2	AlphaC2=2	AlphaT3=2	AlphaC3=2	Beta=1.1	Gamma=1.4	ShapeType=Elastic Perfectly Plastic	FUOverB=1.5	DUTens=1.2	DUComp=1.2	DUBend2=1.2	DUBend3=1.2	DETens=9	DEComp=9	DEBend2=9	DEBend3=9	DegOption=None	DegBEnergy=1	Deg1Bend2=3	Deg1Bend3=3	DegU1Energy=1	Deg2Bend2=5	Deg2Bend3=5	DegC2Energy=1	Deg3Bend2=7	Deg3Bend3=7	DegD3Energy=1	DegEEnergy=1	DefOption=Independent	PU=50	PL=10	IO=2	LS=4	CP=6	CapRatio=1	IsStrLoss=No	AxFBal=0.25	FDOverBAx=0.6	FDOverBBend=0.2	DCBend2=1.5	DCBend3=1.5	DOverCBend=1.5	VU=50	VL=10	IOAtPUVU=2	LSAtPUVU=4	CPAtPUVU=6	IOAtPUVL=2	LSAtPUVL=4	CPAtPUVL=6	IOAtPLVU=2	LSAtPLVU=4	CPAtPLVU=6	IOAtPLVL=2	LSAtPLVL=4	CPAtPLVL=6
T	Hinge Definitions - Parametric - Steel PM2M3	Name	K-PS-A
R	FDType=Moment-Rotation	LengthType=Relative	SSRelLen=0.1	UseYldForce=Yes	AlphaT2=2	AlphaC2=2	AlphaT3=2	AlphaC3=2	Beta=1.1	Gamma=1.4	ShapeType=Elastic Perfectly Plastic	FUOverB=1.5	DUTens=1.2	DUComp=1.2	DUBend2=1.2	DUBend3=1.2	DETens=9	DEComp=9	DEBend2=9	DEBend3=9	DegOption=None	DegBEnergy=1	Deg1Bend2=3	Deg1Bend3=3	DegU1Energy=1	Deg2Bend2=5	Deg2Bend3=5	DegC2Energy=1	Deg3Bend2=7	Deg3Bend3=7	DegD3Energy=1	DegEEnergy=1	DefOption=Independent	PU=50	PL=10	IO=2	LS=4	CP=6	CapRatio=1	UseYldDef=Yes	StrLossType=None	PUOverSF=0.5	PLOverSF=0.2	FDOverBAxPU=0.6	FDOvBBendPU=0.2	FDOverBAxPL=0.6	FDOvBBendPL=0.2	DCBend2PU=1.5	DCBend3PU=1.5	DCBend2PL=1.6	DCBend3PL=1.6	DOvCBendPU=1.5	DOvCBendPL=1.6	IOAtPU=2	LSAtPU=4	CPAtPU=6	IOAtPL=2	LSAtPL=4	CPAtPL=6
T	Hinge Definitions - Parametric - Steel PM2M3	Name	K-PS-B
R	FDType=Moment-Rotation	LengthType=Relative	SSRelLen=0.11	UseYldForce=Yes	AlphaT2=2	AlphaC2=2	AlphaT3=2	AlphaC3=2	Beta=1.1	Gamma=1.4	ShapeType=Elastic Perfectly Plastic	FUOverB=1.5	DUTens=1.2	DUComp=1.2	DUBend2=1.2	DUBend3=1.2	DETens=9	DEComp=9	DEBend2=9	DEBend3=9	DegOption=None	DegBEnergy=1	Deg1Bend2=3	Deg1Bend3=3	DegU1Energy=1	Deg2Bend2=5	Deg2Bend3=5	DegC2Energy=1	Deg3Bend2=7	Deg3Bend3=7	DegD3Energy=1	DegEEnergy=1	DefOption=Independent	PU=50	PL=10	IO=2	LS=4	CP=6	CapRatio=1	UseYldDef=Yes	StrLossType=None	PUOverSF=0.5	PLOverSF=0.2	FDOverBAxPU=0.6	FDOvBBendPU=0.2	FDOverBAxPL=0.6	FDOvBBendPL=0.2	DCBend2PU=1.5	DCBend3PU=1.5	DCBend2PL=1.6	DCBend3PL=1.6	DOvCBendPU=1.5	DOvCBendPL=1.6	IOAtPU=2	LSAtPU=4	CPAtPU=6	IOAtPL=2	LSAtPL=4	CPAtPL=6
T	Hinge Definitions - Fiber PM3	Name	K-F3-A
R	FiberNum=1	Area=0.0004	Coord2=-0.2	Material=4000Psi	SSCurve=SSC1
R	FiberNum=2	Area=0.0004	Coord2=0.2	Material=4000Psi	SSCurve=SSC1
T	Hinge Definitions - Fiber PM3	Name	K-F3-B
R	FiberNum=1	Area=0.00044	Coord2=-0.2	Material=4000Psi	SSCurve=SSC1
R	FiberNum=2	Area=0.0004	Coord2=0.2	Material=4000Psi	SSCurve=SSC1
T	Hinge Definitions - Fiber PM2M3	Name	K-F23-A
R	FiberOpt=User Defined	LengthType=Relative	SSRelLen=0.1	FiberNum=1	Area=0.0004	Coord2=-0.2	Material=4000Psi	SSCurve=SSC1	Coord3=-0.1
R	FiberNum=2	Area=0.0004	Coord2=0.2	Material=4000Psi	SSCurve=SSC1	Coord3=0.1
T	Hinge Definitions - Fiber PM2M3	Name	K-F23-B
R	FiberOpt=User Defined	LengthType=Relative	SSRelLen=0.11	FiberNum=1	Area=0.0004	Coord2=-0.2	Material=4000Psi	SSCurve=SSC1	Coord3=-0.1
R	FiberNum=2	Area=0.0004	Coord2=0.2	Material=4000Psi	SSCurve=SSC1	Coord3=0.1
T	Hinge Definitions - Force Controlled - Moment M3	Name	K-FC-M3-A
R	IsSymmetric=Yes	MaxType=Proportion	RatioPos=1	RatioNeg=-1	ForcePos=0	ForceNeg=0	DropLoad=No	IOPos=1	LSPos=1	CPPos=1	IONeg=-1	LSNeg=-1	CPNeg=-1
T	Hinge Definitions - Force Controlled - Moment M3	Name	K-FC-M3-B
R	IsSymmetric=Yes	MaxType=Proportion	RatioPos=1.1	RatioNeg=-1	ForcePos=0	ForceNeg=0	DropLoad=No	IOPos=1	LSPos=1	CPPos=1	IONeg=-1	LSNeg=-1	CPNeg=-1
T	Hinge Definitions - Force Controlled - Interacting PM2M3	Name	K-FC-PMM-A
R	CapFactor=1	DropLoad=No	IO=1	LS=1	CP=1	IntSurfType=ASCE 41-13	AxLoadDisp=Elastic-Perfectly Plastic	SymType=Doubly Symmetric	NumCurves=5	NumPoints=11	PSF=0.001	M2SF=0.0001	M3SF=0.0001	POvSFFirst=-1	POvSFLast=1	M2OvSFFirst=0	M2OvSFLast=0	M3OvSFFirst=0	M3OvSFLast=0
T	Hinge Definitions - Force Controlled - Interacting PM2M3	Name	K-FC-PMM-B
R	CapFactor=1.1	DropLoad=No	IO=1	LS=1	CP=1	IntSurfType=ASCE 41-13	AxLoadDisp=Elastic-Perfectly Plastic	SymType=Doubly Symmetric	NumCurves=5	NumPoints=11	PSF=0.001	M2SF=0.0001	M3SF=0.0001	POvSFFirst=-1	POvSFLast=1	M2OvSFFirst=0	M2OvSFLast=0	M3OvSFFirst=0	M3OvSFLast=0
