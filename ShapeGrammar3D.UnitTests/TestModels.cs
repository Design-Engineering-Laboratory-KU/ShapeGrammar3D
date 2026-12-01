using Rhino.Geometry;
using ShapeGrammar3D.Classes;
using ShapeGrammar3D.Classes.Elements;
using ShapeGrammar3D.Classes.Rules;

namespace ShapeGrammar3D.UnitTests;

/// <summary>Small structures built in code for tests and benchmarks.</summary>
internal static class TestModels
{
    /// <summary>
    /// A flat grid of beams (nx × ny bays of <paramref name="bay"/> m) at height
    /// <paramref name="height"/> on fixed columns at every grid node, with a downward
    /// point load of <paramref name="loadKN"/> on each beam-level node.
    /// </summary>
    public static SG_Shape GridFrame(int nx, int ny, double bay = 3.0, double height = 3.0, double loadKN = 10.0)
    {
        var shape = new SG_Shape
        {
            Nodes = new List<SG_Node>(),
            Supports = new List<SG_Support>(),
            PointLoads = new List<SG_PointLoad>(),
            LineLoads = new List<SG_LineLoad>(),
            SimpleShapeState = State.alpha
        };

        var mat = SH_Material_Isotrop.Default_Material();
        SH_CrossSection_Beam Section()
        {
            var cs = new SH_CrossSection_Rectangle(200, 200);
            cs.Material = mat;
            return cs;
        }

        int id = 0;
        void Add(Point3d a, Point3d b, string name) =>
            shape.AddNewElement(new SG_Elem1D(new Line(a, b), id++, name, Section()));

        for (int j = 0; j <= ny; j++)
            for (int i = 0; i < nx; i++)
                Add(new Point3d(i * bay, j * bay, height), new Point3d((i + 1) * bay, j * bay, height), "beam");
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j < ny; j++)
                Add(new Point3d(i * bay, j * bay, height), new Point3d(i * bay, (j + 1) * bay, height), "beam");
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= ny; j++)
                Add(new Point3d(i * bay, j * bay, 0), new Point3d(i * bay, j * bay, height), "column");

        foreach (var nd in shape.Nodes)
        {
            if (Math.Abs(nd.Pt.Z) < 1e-9)
            {
                var sup = new SG_Support("111111", nd.Pt) { Node = nd };
                nd.Support = sup;
                shape.Supports.Add(sup);
            }
            else
            {
                shape.PointLoads.Add(new SG_PointLoad(new Vector3d(0, 0, -loadKN), Vector3d.Zero, nd.Pt));
            }
        }

        return shape;
    }

    /// <summary>Subdivision rule for the "beam" elements: 1–4 segments per beam, chosen by the genes.</summary>
    public static List<SG_Rule> SubdivisionRules(double bay = 3.0) =>
        new() { new SG_AutoRule01_3D(new List<string> { "beam" }, maxSegLen: bay / 1.5, randomizePositions: true, minSegLen: bay / 4.0) };
}
