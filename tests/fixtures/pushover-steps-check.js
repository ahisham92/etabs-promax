// The performance point of FEMA 440 EL while the frame is elastic, from the run's own files (PushoverPack), against ETABS 23.2.0's own
// window: test model RS1P, PUSHX, joint 23, ASCE 7-10 with Ss 1, S1 0.4, site class D, damping 0.05 (picture of 2026-12-31).
const own = JSON.parse(require("fs").readFileSync(process.argv[2], "utf8")).cases.PUSHX, g = 9.80665, u = own.joints["23"], cap = [[0, 0]];
for (let i = 1; i < u.length; i++) { const [a, b] = own.x[i], d = u[i][0]; if (d / (a * d / b) > cap[cap.length - 1][0]) cap.push([d / (a * d / b), own.shear[i][0] / (a * a / b * g)]); }
const r = rwnLinearize(cap, {sa: T => rwn7(T, 1.1, 0.64, 8), b0: 5, g}), want = {d: 0.026934, a: null, teff: 0.372, beff: 13.43, mu: 3.006536, m: 2.021018};
for (const [k, v] of Object.entries(want)) if (v !== null && Math.abs(r[k] / v - 1) > 3e-4) throw new Error(`${k} ${r[k]}, ETABS ${v}`);
console.log("ok");
