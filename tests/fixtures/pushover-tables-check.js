// SAP2000 26.3's own pushover result tables (our test model RS2U run with named sets, RS2W, 2026-12-31): its FEMA 356 and ASCE 41-13 tables
// have the displacement under BaseForce and the shear under Displ. In other units both still come out right.
const T = {}; let t = null;
for (const l of require("fs").readFileSync(process.argv[2], "utf8").split(/\r?\n/).filter(Boolean).map(l => l.split("\t"))) if (l[0] === "TABLE") t = T[l[1]] = {name: l[1], fields: null, rows: []}; else if (!t.fields) t.fields = l; else t.rows.push(t.fields.map((_, i) => l[i] ?? ""));
const mm = convertTables(T, {force: "kN", length: "m"}, {force: "N", length: "mm"}), of = (n, r, f) => { const x = Object.entries(mm).find(([k]) => k.includes(n))[1]; return +x.rows[r][x.fields.indexOf(f)]; }, near = (a, b, w) => { if (Math.abs(a / b - 1) > 1e-5) throw new Error(`${w}: ${a}, wanted ${b}`); };
if (Object.values(T).map(x => pushSwapped(x)).join() !== "true,true,false,false,false") throw new Error("the tables the other way round: " + Object.values(T).map(x => pushSwapped(x)));
for (const n of ["FEMA356", "ASCE 41-13"]) { near(of(n, 40, "BaseForce"), 350, n + " displacement"); near(of(n, 40, "Displ"), 6254343.471, n + " shear"); near(of(n, 0, "Ki"), 17758.66, n + " Ki"); near(of(n, 0, "Weight"), 875517, n + " weight"); }
near(of("FEMA356", 0, "TDDispl"), 164.731, "target"); near(of("FEMA356", 0, "TDShear"), 2946890, "target's shear"); near(of("FEMA356", 0, "Vy"), 2301691, "Vy"); near(of("ASCE 41-13", 0, "Dy"), 133.71, "Dy"); near(of("Force Disp", 40, "BaseForce"), 6254343, "shear");
const all = new Set(Object.values(T).flatMap(x => x.fields)), asked = [...process.argv[3].matchAll(/"((?:PPt|TD)\w+)"/g)].map(m => m[1]).filter(k => !all.has(k)); if (asked.length) throw new Error("no such field in SAP2000's tables: " + asked);
console.log("ok");
