using Rhino.Geometry;
using ShapeGrammar3D.Classes.Toolbox;

namespace ShapeGrammar3D.UnitTests;

/// <summary>
/// SolveLS against hand calculations. Units of the toolbox: lengths in m, section
/// dimensions in mm, E in N/mm², loads in kN; displacements come out in m and
/// reactions in N / N·m.
/// </summary>
[TestClass]
public class SolverTests
{
    private const double E = 210000.0;   // N/mm²
    private const double G = 81000.0;    // N/mm²
    private const double B = 100.0;      // mm (square section)

    private static TB_Section Square() =>
        new Section_Rect(new TB_Material("S355", E, G, 78.5, 1.2e-5, 355), "100x100", B, B);

    private static double EI => E * (B * B * B * B / 12.0) * 1e-6;   // N·m²
    private static double EA => E * B * B;                            // N

    private static TB_Model Solve(List<TB_Element_1D> elems, List<TB_Support> sups, List<TB_Load> loads)
    {
        var model = new TB_Model(elems, sups, loads);
        Assert.IsTrue(model.Validity.All(v => v), "supports and loads must attach to nodes");
        return new SolveLS(ref model).Mdl;
    }

    private static TB_Element_1D Beam(Point3d a, Point3d b) =>
        new(new Line(a, b), "beam", Square(), new Vector3d(0, 0, 1), a.DistanceTo(b));

    private static double[] DispAt(TB_Model m, Point3d p) =>
        m.Nodes.Single(n => n.Pt.DistanceTo(p) < 1e-9).Disps[0];

    [TestMethod]
    public void Cantilever_TipLoad_DeflectionRotationAndReactions()
    {
        const double L = 2.0, P = 1.0; // m, kN
        var tip = new Point3d(L, 0, 0);
        var model = Solve(
            new List<TB_Element_1D> { Beam(Point3d.Origin, tip) },
            new List<TB_Support> { new TB_Support(Point3d.Origin, "111111") },
            new List<TB_Load> { new TB_Load_Point(tip, new Vector3d(0, 0, -P), Vector3d.Zero, 0) });

        double pN = P * 1000.0;
        double[] d = DispAt(model, tip);
        Assert.AreEqual(-pN * L * L * L / (3 * EI), d[2], 1e-9, "tip deflection PL³/3EI");
        Assert.AreEqual(pN * L * L / (2 * EI), Math.Abs(d[4]), 1e-9, "tip rotation PL²/2EI");
        Assert.AreEqual(0.0, d[0], 1e-12);
        Assert.AreEqual(0.0, d[1], 1e-12);

        var r = model.Sups[0].React[0];
        Assert.AreEqual(pN, r[2], 1e-6, "vertical reaction balances the load");
        Assert.AreEqual(pN * L, Math.Abs(r[4]), 1e-6, "fixed-end moment PL");
        Assert.AreEqual(0.0, r[0], 1e-6);
    }

    [TestMethod]
    public void Cantilever_AxialLoad_Extension()
    {
        const double L = 2.0, P = 10.0;
        var tip = new Point3d(L, 0, 0);
        var model = Solve(
            new List<TB_Element_1D> { Beam(Point3d.Origin, tip) },
            new List<TB_Support> { new TB_Support(Point3d.Origin, "111111") },
            new List<TB_Load> { new TB_Load_Point(tip, new Vector3d(P, 0, 0), Vector3d.Zero, 0) });

        Assert.AreEqual(P * 1000.0 * L / EA, DispAt(model, tip)[0], 1e-12, "PL/EA");
        Assert.AreEqual(-P * 1000.0, model.Sups[0].React[0][0], 1e-6);

        // member end forces: tension P along the bar
        double[] f = model.Elem1Ds[0].Calc_Forces(0);
        Assert.AreEqual(P * 1000.0, Math.Abs(f[0]), 1e-6);
        Assert.AreEqual(P * 1000.0, Math.Abs(f[6]), 1e-6);
    }

    [TestMethod]
    public void SimplySupportedBeam_MidspanLoad()
    {
        const double L = 4.0, P = 1.0;
        var a = Point3d.Origin;
        var mid = new Point3d(L / 2, 0, 0);
        var b = new Point3d(L, 0, 0);
        var model = Solve(
            new List<TB_Element_1D> { Beam(a, mid), Beam(mid, b) },
            new List<TB_Support>
            {
                new TB_Support(a, "111100"),   // pin + torsion restraint
                new TB_Support(b, "011000"),   // roller in x
            },
            new List<TB_Load> { new TB_Load_Point(mid, new Vector3d(0, 0, -P), Vector3d.Zero, 0) });

        double pN = P * 1000.0;
        Assert.AreEqual(-pN * L * L * L / (48 * EI), DispAt(model, mid)[2], 1e-9, "PL³/48EI");
        Assert.AreEqual(pN / 2, model.Sups[0].React[0][2], 1e-6);
        Assert.AreEqual(pN / 2, model.Sups[1].React[0][2], 1e-6);
    }

    [TestMethod]
    public void PlaneTruss_SymmetricTriangle()
    {
        // Two inclined bars meeting at the apex; pinned at both feet. Bars carry only
        // axial force: N = P / (2 sin α), compression.
        const double span = 4.0, h = 1.5, P = 10.0;
        var left = Point3d.Origin;
        var right = new Point3d(span, 0, 0);
        var apex = new Point3d(span / 2, 0, h);
        var model = Solve(
            new List<TB_Element_1D> { Beam(left, apex), Beam(right, apex) },
            new List<TB_Support> { new TB_Support(left, "111111"), new TB_Support(right, "111111") },
            new List<TB_Load> { new TB_Load_Point(apex, new Vector3d(0, 0, -P), Vector3d.Zero, 0) });

        double len = Math.Sqrt(span * span / 4 + h * h);
        double sinA = h / len;
        double nExpected = P * 1000.0 / (2 * sinA);

        foreach (var el in model.Elem1Ds)
        {
            double[] f = el.Calc_Forces(0);
            // a stiff frame with fixed feet carries the load almost purely axially
            Assert.AreEqual(nExpected, Math.Abs(f[0]), nExpected * 0.01);
        }
        Assert.AreEqual(P * 1000.0, model.Sups.Sum(s => s.React[0][2]), 1e-6, "ΣRz = P");
        Assert.AreEqual(0.0, model.Sups.Sum(s => s.React[0][0]), 1e-6, "ΣRx = 0");
    }
}
