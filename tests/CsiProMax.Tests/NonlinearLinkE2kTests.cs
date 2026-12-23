using CsiProMax.Model;

/// <summary>
/// ETABS 20.0.0 read the Engine's U1STIFF line for a friction isolator as no stiffness (KE 0) and could not build the
/// analysis model, so the Engine's run never analysed (Ehab's PC, 2026-12-14). ETABS writes a nonlinear link's
/// effective values on its direction's line, DOF "U1" KE 10000 CE 2, and that is what the .e2k now carries.
/// </summary>
static class NonlinearLinkE2kTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("links: a nonlinear link's effective stiffness and damping go on its DOF line, as ETABS writes it; a linear link keeps U1STIFF", () =>
        {
            var m = new StructuralModel();
            PropertyDefs.SetLink(m, "CPM-LFRI", "FRICTION ISOLATOR", new Dictionary<string, (double, double)> { ["U1"] = (10000, 0), ["U2"] = (50, 2) });
            PropertyDefs.SetLink(m, "CPM-LLIN", "LINEAR", new Dictionary<string, (double, double)> { ["U1"] = (1000, 5) });
            var raw = m.Passthrough.Single(r => r.Heading == PropertyDefs.LinkHeading).Lines;
            var etabs = PropertyDefs.LinksForEtabs(raw).Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l))).ToList();
            Check(etabs.Contains("LINKPROP \"CPM-LFRI\" DOF \"U1\" KE 10000 NONLIN \"Yes\" K 10000"), "U1 on its DOF line, nonlinear as a friction isolator needs: " + string.Join(" | ", etabs));
            Check(etabs.Contains("LINKPROP \"CPM-LFRI\" DOF \"U2\" KE 50 CE 2"), "U2 with its damping: " + string.Join(" | ", etabs));
            Check(!etabs.Any(l => l.Contains("CPM-LFRI") && l.Contains("STIFF")), "no STIFF line left for the isolator");
            Check(etabs.Contains("LINKPROP \"CPM-LLIN\" U1STIFF 1000") && etabs.Contains("LINKPROP \"CPM-LLIN\" U1DAMP 5"), "the linear link as before");
            // ETABS 23.2's own word for the damper, both ways (I01 and GP4, 2026-12-23).
            Check(PropertyDefs.LinksForEtabs(["  LINKPROP \"D\" TYPE \"DAMPER\""]).Single().Contains("\"DAMPER - EXPONENTIAL\""), "a damper in ETABS's word");
            var damper = new StructuralModel();
            damper.Passthrough.Add(new RawSection { Heading = PropertyDefs.LinkHeading, Lines = ["  LINKPROP \"D\" TYPE \"DAMPER - EXPONENTIAL\""] });
            Check(PropertyDefs.Links(damper).Single().Type == "DAMPER", "ETABS's damper is the Engine's");
            Check(PropertyDefs.LinksForEtabs(PropertyDefs.LinksForEtabs(raw)).SequenceEqual(PropertyDefs.LinksForEtabs(raw)), "a second pass changes nothing");
        });
        yield return ("links: ETABS's own DOF \"U1\" KE line reads back as the direction's effective stiffness and damping", () =>
        {
            var m = new StructuralModel();
            m.Passthrough.Add(new RawSection { Heading = PropertyDefs.LinkHeading, Lines = [
                "  LINKPROP  \"CPM-LFRI\"  TYPE \"FRICTION ISOLATOR\"  MASS 0.01",
                "  LINKPROP  \"CPM-LFRI\"  DOF \"U1\"  KE 10000 NONLIN \"Yes\"  K 10000 CDAMP 0",
                "  LINKPROP  \"CPM-LFRI\"  DOF \"U2\"  KE 50 CE 2 NONLIN \"Yes\"  K 1000 CSLOW 0.03"] });
            var l = PropertyDefs.Links(m).Single();
            Check(l.Type == "FRICTION ISOLATOR" && l.Dofs["U1"] == (10000, 0) && l.Dofs["U2"] == (50, 2), "read: " + string.Join(", ", l.Dofs.Select(d => $"{d.Key}={d.Value}")));
            Check(PropertyDefs.LinksForEtabs(m.Passthrough[0].Lines).SequenceEqual(m.Passthrough[0].Lines), "ETABS's own lines are written as they are");
        });
    }
}
