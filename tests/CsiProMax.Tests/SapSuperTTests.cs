using System.Diagnostics;
using System.Globalization;

/// <summary>
/// SAP2000's Precast Super-T girder outline (PR 854 left it a reading of the picture, 3-11% off). SAP2000 26.3 saved
/// CPM-PCST in P10 (pc-captures/sap-forms/P10-tiles, 2026-12-14): B1 .84 B2 .814 B3 .674 B4 .1 BL BR .995 D1 1.225 D2 .26
/// D3 .064 D4 .075 T1 T2 .1 C1 C2 .02, open flange, chamfer, and its General row holds the values checked here. The
/// viewer's sapGirderShape must give the same area, I33, I22, section moduli and centroid.
/// </summary>
static class SapSuperTTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // P10.$2k "Frame Section Properties 01 - General", SectionName=CPM-PCST.
    const double A = 0.5319615149833518, I33 = 0.10224102048260392, I22 = 0.10687087175331085, S33Top = 0.15331318003760547,
        S33Bot = 0.18318722728195844, S22 = 0.10740791130986015, CG2 = -0.05437691467573558;

    // The same rule as viewer.html's sapGirderShape: inner web face from (B1/2, 0) to (B3/2, D2 + D3 above the soffit),
    // outer face parallel through (B2/2, soffit), vee void bottom, flange T2 with chamfer C2, haunch B4 x D4, chamfer C1.
    static List<(double X, double Y)> Outline()
    {
        double B1 = .84, B2 = .814, B3 = .674, B4 = .1, BL = .995, BR = .995, D1 = 1.225, D2 = .26, D3 = .064, D4 = .075, T2 = .1, C1 = .02, C2 = .02;
        double s = (B1 - B3) / 2 / (D1 - D2 - D3), yh = -T2 - D4, yv = -D1 + D2 + D3;
        double Ox(double y) => B2 / 2 + s * (y + D1);
        List<(double, double)> Side(double b, int k) => [(k * b, 0), (k * b, -T2 + C2), (k * (b - C2), -T2), (k * (Ox(yh) + B4), -T2), (k * Ox(yh), yh), (k * B2 / 2, -D1 + C1), (k * (B2 / 2 - C1), -D1)];
        var left = Side(BL, -1); left.Reverse();
        return [.. Side(BR, 1), .. left, (-B1 / 2, 0), (-B3 / 2, yv), (0, -D1 + D2), (B3 / 2, yv), (B1 / 2, 0)];
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 super-t: the outline gives SAP2000's own area, I33, I22, section moduli and centroid (P10 CPM-PCST)", () =>
        {
            var p = Outline();
            double a = 0, sx = 0, sy = 0, ixx = 0, iyy = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var (x0, y0) = p[i]; var (x1, y1) = p[(i + 1) % p.Count]; double c = x0 * y1 - x1 * y0;
                a += c / 2; sx += (x0 + x1) * c / 6; sy += (y0 + y1) * c / 6; ixx += (y0 * y0 + y0 * y1 + y1 * y1) * c / 12; iyy += (x0 * x0 + x0 * x1 + x1 * x1) * c / 12;
            }
            if (a < 0) { a = -a; sx = -sx; sy = -sy; ixx = -ixx; iyy = -iyy; }
            double yc = sy / a, i33 = ixx - a * yc * yc, i22 = iyy - a * (sx / a) * (sx / a), lo = p.Min(q => q.Y), hi = p.Max(q => q.Y);
            bool Near(double x, double y) => Math.Abs(x / y - 1) < 1e-12;
            Check(Near(a, A) && Near(i33, I33) && Near(i22, I22), $"A {a} I33 {i33} I22 {i22} are not SAP2000's {A} {I33} {I22}");
            Check(Near(i33 / (hi - yc), S33Top) && Near(i33 / (yc - lo), S33Bot) && Near(i22 / .995, S22) && Math.Abs(yc - (lo + hi) / 2 - CG2) < 1e-12, "section moduli or centroid differ");
        });

        yield return ("sap2000 super-t: the viewer builds the outline by SAP2000's rule and refuses what P10 did not prove", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("const s = (v.B1 - v.B3) / 2 / (v.D1 - v.D2 - v.D3), ox = y => v.B2 / 2 + s * (y + v.D1)"), "the Super-T web is not SAP2000's");
            Check(html.Contains("function sapSuperTUnknown(v, closed, corner, max)") && html.Contains("out.push(\"Closed Flange\")") && html.Contains("for (const f of [\"B5\", \"B6\", \"D5\"])"), "unproven Super-T options are not named");
            Check(html.Contains("const sapGirderRefused = true;"), "the girder forms write J and shear areas that are not SAP2000's (exact or refused)");
            // Run the viewer's own function when node is on the PATH (GitHub's runners have it).
            int a0 = html.IndexOf("function sapGirderShape"), a1 = html.IndexOf("function sapGirderSvg");
            var js = html[a0..a1].Replace("function sapGirderShape", "globalThis.sapGirderShape = function").Replace("function sapSuperTUnknown", "globalThis.sapSuperTUnknown = function")
                .Replace("function sapGirderProps", "globalThis.sapGirderProps = function")
                + "\nglobalThis.sapGirders = {\"PC Conc Super-T Girder\": {}};" // the list of girder forms, which stands before these functions in the page
                + "\nconst v = {B1: .84, B2: .814, B3: .674, B4: .1, B5: 0, B6: 0, BL: .995, BR: .995, D1: 1.225, D2: .26, D3: .064, D4: .075, D5: 0, T1: .1, T2: .1, C1: .02, C2: .02};"
                + "\nconst p = sapGirderProps(\"PC Conc Super-T Girder\", v, false); console.log([p.A, p.I33, p.I22, p.S33Top, p.S33Bot, p.S22Left, p.CG2, sapSuperTUnknown(v, false, \"Chamfer\", false).length, sapSuperTUnknown({...v, B5: .01}, true, \"Radius\", true).length].join(\" \"));";
            var file = Path.Combine(Path.GetTempPath(), "cpm-supert-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, js);
            try
            {
                Process? node;
                try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; }   // no node here: the source checks above stand
                if (node == null) return;
                var output = node.StandardOutput.ReadToEnd(); var error = node.StandardError.ReadToEnd(); node.WaitForExit();
                Check(node.ExitCode == 0, "node: " + error);
                var n = output.Trim().Split(' ').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                bool Near(double x, double y) => Math.Abs(x / y - 1) < 1e-12;
                Check(Near(n[0], A) && Near(n[1], I33) && Near(n[2], I22) && Near(n[3], S33Top) && Near(n[4], S33Bot) && Near(n[5], S22) && Math.Abs(n[6] - CG2) < 1e-12, "viewer gives " + output);
                Check(n[7] == 0 && n[8] == 4, "viewer names the wrong unproven options: " + output);
            }
            finally { File.Delete(file); }
        });
    }
}
