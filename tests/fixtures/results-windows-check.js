// The numbers of the results windows (viewer.html, rwn*): hand checks, then ETABS 23.2's own pushover target points (ResultsWindowsTests.cs).
const eq = (a, b, w) => { if (JSON.stringify(a) !== JSON.stringify(b)) throw new Error(w + ": " + JSON.stringify(a)); };
const near=(a,b,t,w)=>{if(!(Math.abs(a-b)<=t*Math.max(1e-12,Math.abs(b))))throw new Error(w+": "+a+" vs "+b)};
// elastic-perfectly plastic
const g=9.81, c=rwnCurve([[0.05,500],[0.1,1000],[0.2,1000],[0.3,1000],[0.6,1000]]);
let i=rwnIdeal(c,0.3); near(i.vy,1000,1e-6,"vy"); near(i.ke,10000,1e-6,"ke"); near(i.alpha,0,1,"al");
const sa=T=>T<0.5?1:0.5/T;
let r=rwnCoefficient(c,{w:10000,c0:1.3,cm:1,ti:0.8,sa,a:60,g});
const R=0.625/(0.1), C1=1+(R-1)/(60*0.64); near(r.d,1.3*C1*0.625*g*0.64/(4*Math.PI**2),1e-9,"dm");
// elastic case
r=rwnCoefficient(c,{w:1000,c0:1.3,cm:1,ti:0.2,sa:T=>0.3,a:60,g}); near(r.d,1.3*0.3*g*0.04/(4*Math.PI**2),1e-9,"dm el");
// linearisation: elastic
const cs=rwnCurve([[0.02,0.2],[0.1,1],[0.2,1],[0.4,1]]);
let l=rwnLinearize(cs,{sa:T=>0.4,b0:5,g}); const t0=2*Math.PI/Math.sqrt(10*g); near(rwnB(5),1.0025,1e-3,"B5"); near(l.d,0.4/rwnB(5)*g*(t0/2/Math.PI)**2,1e-9,"el elastic");
l=rwnLinearize(cs,{sa:T=>1.2*Math.min(1,0.7/T),b0:5,g}); if (!(l.d > 0.04 && l.mu > 1)) throw new Error("yielded " + l.d + " " + l.mu);
near(rwnEffective(3,0,1,5).beff,4.9*4-1.1*8+5,1e-9,"beff3"); near(rwnEffective(3,0,1,5).teff,1+.8-.304,1e-9,"teff3");
// N2 long period: equal displacement
let n=rwnN2(c,{m:1000,gamma:1.25,se:T=>3/T,tc:0.5}); const dy=2*(0.08-0.5*0.08*800/800); near(n.dy,0.08,1e-9,"n2dy"); near(n.t,2*Math.PI*Math.sqrt(1000*.08/800),1e-9,"n2t"); near(n.d,1.25*3/n.t*(n.t/2/Math.PI)**2,1e-9,"n2d");
n=rwnN2(c,{m:1000,gamma:1.25,se:T=>3/T,tc:0.5,italian:true}); near(n.dy,0.08,1e-6,"ntc");
n=rwnN2(c,{m:1000,gamma:1.25,se:T=>10,tc:3,italian:true}); near(n.dt,n.det/n.q*(1+(n.q-1)*3/n.t),1e-9,"short");
// spectrum: a steady sine at the oscillator's own period
const dt=.005,a=[];for(let k=0;k<12000;k++)a.push(Math.sin(2*Math.PI*k*dt)); let s=rwnSpectrum(a,dt,[0,1,0.02,20],0.05); near(s[1].psa,10,2e-3,"res"); near(s[2].sa,1,1e-2,"stiff");
near(rwnSpectrum([1,1,1,1,1,1,1,1,1,1,1,1,1,1],.1,[1],0)[0].sd,2/(4*Math.PI**2),1e-2,"step");
// files
const T=rwnText('TABLE:  "HINGE STATES"\r\n   Story=S1   UniqueName=12   "Hinge State"=x HingeState="A to B"   M3=-1.5E-03 _\r\n   HingeStatus="A to ""IO"\r\n \r\nEND TABLE DATA'); eq(T[0].rows, [["S1","12","x","A to B","-1.5E-03","A to \"IO"]], "text");
const X=rwnSheet([["TABLE:  Soil Pressures"],["Story","Joint","SoilPressure"],["","","lb/ft²"],["Base",4,-100],[]]); eq(X[0].rows, [["Base","4","-100"]], "sheet");
near(+rwnInUnits(X[0],{force:"kN",length:"m"}).rows[0][2],-4.78802589804,1e-9,"psf");
for (const [u,e] of [["kN-m/m",[1,0]],["MPa",[1,-2]],["Text",null],["kip-in",[1,1]],["mm",[0,1]],["Unitless",null],["m/sec²",[0,1]],["rad",null],["rad/m",[0,-1]]]) if(JSON.stringify((rwnUnit(u)||[null]).slice(0,2))!==JSON.stringify(e||[null])) throw new Error("unit " + u);
eq(["A to B","A to <=B",">E","LS to CP","> CP"].map(rwnHinge), ["AtoB","AtoB","BeyondE","LStoCP","BeyondCP"], "hinges");
// ETABS 23.2's own numbers (pictures of its Static Pushover Curve, 2026-12-31).
{
  const rows = require("fs").readFileSync(process.argv[2], "utf8").split(/\r?\n/).filter(l => l && l[0] !== "#").map(l => l.split(" ").map(Number)), g = 9.80665, w = 1471.256, pf1 = rows[0][2], curve = [[0, 0], ...rows.map(r => [r[0], r[1]])];
  const cap = [[0, 0], ...rows.map(r => [r[0] / r[2], r[1] / r[3]])], n2 = [[0, 0], ...rows.map(r => [r[0] / pf1, r[1] / r[3]])], t1 = 2 * Math.PI * Math.sqrt(cap[1][0] / (cap[1][1] * g)), ms = 1.1, m1 = 0.64;
  near(pf1, 1.23949, 3e-5, "Gamma"); near(Math.max(...cap.map(p => p[1])), 7.768905, 1e-4, "largest Sa"); near(Math.max(...cap.slice(0, 31).map(p => p[0])), 0.221624, 5e-5, "its Sd");
  let k = rwnCoefficient(curve, {w, c0: d => rwnAt(rows.map(r => [r[0], r[2]]), d), cm: 1, ti: t1, sa: T => rwn7(T, ms, m1, 8) / rwnB(5), a: 60, g, program: true}).at;
  near(k.c0, 1.239196, 5e-5, "C0"); near(k.c1, 0.931383, 5e-5, "C1"); near(k.c2, 1.001486, 1e-5, "C2"); near(k.sa, 1.097405, 1e-5, "Sa"); near(k.r, 0.711247, 1e-5, "uStrength"); near(k.vy, 2270.0455, 1e-5, "Vy"); near(k.dy, 0.073021, 1e-5, "Dy"); near(k.ki, 31073.817, 1e-4, "Ki"); near(k.ke, 31087.774, 1e-4, "Ke");
  near(k.d, 0.022313, 1e-4, "target of ASCE 41-13");
  // Past the first yield (pictures "inelastic", 2026-12-31): Ss, S1 and site class of each, then ETABS's own numbers.
  const c0 = d => rwnAt(rows.map(r => [r[0], r[2]]), d), much = (r, want, by, said) => { for (const x in want) near(r[x], want[x], by, said + " " + x); };
  for (const [ss, s1, a, want] of [[5, 4.5, 60, {d: 0.160175, v: 4366.6295, c0: 1.252898, c1: 1.393869, c2: 1.048962, sa: 4.988203, r: 2.657482, dy: 0.088833, vy: 2761.6075, alpha: 0.72367}], [6, 6.5, 90, {d: 0.175701, v: 4562.9698, c0: 1.245689, c1: 1.285708, c2: 1.057968, sa: 5.985843, r: 2.803476, dy: 0.101048, vy: 3141.3535, alpha: 0.612557}]])
    much(rwnCoefficient(curve, {w, c0, cm: 1, ti: t1, sa: T => rwn7(T, ss, s1, 8) / rwnB(5), a, g, program: true}).at, want, 1e-3, "ASCE 41-13 at Ss " + ss);
  for (const [ss, s1, want] of [[5, 4.5, {d: 0.091243, a: 4.917472, tsec: 0.273, teff: 0.28, mu: 1.561049, beff: 6.35, m: 1.048714}], [6, 6.5, {d: 0.114712, a: 5.957086, tsec: 0.278, teff: 0.293, mu: 1.79405, beff: 7.54, m: 1.10975}]])
    much(rwnLinearize(cap, {sa: T => rwn7(T, ss, s1, 8), b0: 5, g}), want, 2e-3, "FEMA 440 EL at Ss " + ss);
  const e3 = rwnN2(n2.map(([d, a]) => [d, a * g]), {m: 1, gamma: 1, se: T => rwnDesign(T, 3, 1.2, 2.5, 1, 0.15, 0.5, 2, 0.2, false) * g, tc: 0.5, iterate: true});
  much({...e3, fy: e3.fy / g, d: e3.dt * pf1, v: rwnAt(curve, e3.dt * pf1)}, {d: 0.251476, v: 5388.0815, fy: 7.556, dy: 0.151863, det: 0.18089, q: 1.191144, dt: 0.202887}, 2e-4, "EC 8 at 3 g");
  // Past the end of the curve, at 5 g on ground D: along the flat line.
  const e5 = rwnN2(n2.map(([d, a]) => [d, a * g]), {m: 1, gamma: 1, se: (s => T => s(T) * g)(rwnSteps(T => rwnDesign(T, 5, 1.35, 2.5, 1, 0.2, 0.8, 2, 0.2, false), 0.2, 0.8, 2)), tc: 0.8, iterate: true});
  much({...e5, fy: e5.fy / g, se: e5.se / g}, {fy: 7.769, dy: 15.823621, t: 2.863, se: 3.952, det: 8.050122, dt: 8.050122}, 3e-4, "EC 8 at 5 g"); if (!e5.past || e3.past) throw new Error("past the curve");
  // Type 2, ground B (pictures of 2027-01-01): at 3 g a target on the curve, at 3.5 g the iteration goes round and ETABS says that none was found, with the values of the step it stopped at.
  const b2 = ag => rwnN2(n2.map(([d, a]) => [d, a * g]), {m: 1, gamma: 1, se: (s => T => s(T) * g)(rwnSteps(T => rwnDesign(T, ag, 1.35, 2.5, 1, 0.05, 0.25, 1.2, 0.2, false), 0.05, 0.25, 1.2)), tc: 0.25, iterate: true}), b3 = b2(3), b35 = b2(3.5);
  near(b3.dt, 0.183142, 2e-4, "ec8 3 g"); near(b3.dy, 0.141377, 2e-4, "ec8 3 g dy"); near(b3.fy / g, 7.231, 1e-3, "ec8 3 g fy"); if (!b3.found || b3.past) throw new Error("ec8 3 g is found on the curve");
  near(b35.dt, 0.205447, 2e-4, "ec8 3.5 g"); near(b35.fy / g, 6.997, 1e-3, "ec8 3.5 g fy"); near(b35.t, 0.272, 5e-4, "ec8 3.5 g T"); if (b35.found) throw new Error("ec8 3.5 g has no target");
  const n3 = rwnN2(n2.map(([d, a]) => [d, a * g]), {m: 1, gamma: 1, se: T => rwnDesign(T, 3, 0.9, 2.4438, 1, 0.24, 0.722, 13.6, 0.2, true) * g, tc: 0.722, italian: true, t: t1});
  much({...n3, d: n3.dt * pf1, v: rwnAt(curve, n3.dt * pf1)}, {d: 0.142552, v: 4034.2117, det: 0.115009, dy: 0.132515}, 3e-4, "NTC at 3 g");
  // Response Spectrum Curves of joint 1 of Story3 in the modal history LMH: ETABS's own table, mm/sec2, dampings 0, 0.02, 0.03, 0.05, 0.07, 0.1.
  const h = require("fs").readFileSync(process.argv[3], "utf8").split(/\s+/).filter(x => x).map(Number);
  for (const [f, ...want] of [[33, 4413.66, 4411.51, 4411.36, 4411.3, 4411.28, 4410.75], [25, 4533.06, 4526.9, 4520.59, 4506.16, 4490.82, 4468.64], [22, 6220.3, 4607.53, 4489.96, 4457.22, 4443.6, 4429.78], [18, 4575.16, 4261.42, 4302.67, 4335.34, 4342.67, 4341.39], [13, 4365.69, 4358.46, 4356.08, 4351.82, 4347.71, 4341.47], [1.6, 71468.798]])
    want.forEach((v, i) => near(1000 * rwnSpectrum(h, 0.05, [1 / f], [0, 0.02, 0.03, 0.05, 0.07, 0.1][i])[0].psa, v, 5e-5, "spectrum at " + f + " Hz"));
  if (typeof periods !== "undefined") { eq(periods.length, 49, "default frequencies"); let top = [0, 0]; for (const x of rwnSpectrum(h, 0.05, periods.map(f => 1 / f), 0)) if (x.psa > top[1]) top = [x.T, x.psa]; near(top[0], 0.625, 1e-9, "the period of the largest"); near(1000 * top[1], 71468.798, 5e-5, "the largest"); }
  const ec = rwnN2(n2.map(([d, a]) => [d, a * g]), {m: 1, gamma: 1, se: T => rwnDesign(T, 0.4, 1.2, 2.5, 2, 0.15, 0.5, 2, 0.2, false) * g, tc: 0.5, iterate: true});
  near(ec.dt * pf1, 0.012963, 3e-4, "dt of EC 8"); near(rwnAt(curve, ec.dt * pf1), 402.8155, 3e-4, "its shear"); near(ec.dy, 0.010458, 2e-4, "dy*"); near(ec.fy / g, 0.6, 1e-3, "Fy*"); near(ec.t, 0.265, 2e-3, "T*");
  const nt = rwnN2(n2.map(([d, a]) => [d, a * g]), {m: 1, gamma: 1, se: T => rwnDesign(T, 0.1972, 1.2, 2.4438, 1, 0.152134, 0.456403, 2.3888, 0.2, true) * g, tc: 0.456403, italian: true, t: t1});
  near(nt.dt * pf1, 0.012494, 3e-4, "dt of NTC"); near(rwnAt(curve, nt.dt * pf1), 388.2512, 3e-4, "its shear"); near(nt.fy / g, 7.085, 3e-4, "Fy* of NTC"); near(nt.dy, 0.132515, 3e-4, "dy* of NTC");
  const sh = rwnShape([[2, 0.3, 0.4], [1, 0, 0.5]], 0.5); near(sh.pf, 1, 1e-12, "shape"); near(sh.star, 3, 1e-12, "shape mass"); near(rwnNear([[0, 0, 1], [1, 0, 3]], 0.5, 0), 2, 1e-12, "between two joints");
  const al = rwnAlong([[0, 0], [2, 0]], [[[0.5, -1], [0.5, 1], 1, 3], [[1.5, 0], [2, 0], 5, 6]]); eq(al.map(x => x.map(v => +v.toFixed(6))), [[0.5, 2], [1.5, 5], [2, 6]], "along a line");
}
console.log("ok");
