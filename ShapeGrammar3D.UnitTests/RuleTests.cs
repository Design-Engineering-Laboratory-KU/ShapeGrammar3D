using Rhino.Geometry;
using ShapeGrammar3D.Classes;
using ShapeGrammar3D.Classes.Elements;
using ShapeGrammar3D.Classes.Rules;

namespace ShapeGrammar3D.UnitTests;

[TestClass]
public class RuleTests
{
    private static SG_Shape SingleBeam(double length)
    {
        var shape = new SG_Shape
        {
            Nodes = new List<SG_Node>(),
            Supports = new List<SG_Support>(),
            PointLoads = new List<SG_PointLoad>(),
            LineLoads = new List<SG_LineLoad>(),
        };
        var cs = new SH_CrossSection_Rectangle(200, 200) { Material = SH_Material_Isotrop.Default_Material() };
        shape.AddNewElement(new SG_Elem1D(new Line(Point3d.Origin, new Point3d(length, 0, 0)), 0, "beam", cs));
        return shape;
    }

    private static SG_Genotype Genes(int marker, int count, double value)
    {
        var ints = new List<int> { marker };
        var doubles = new List<double> { marker };
        for (int i = 0; i < count; i++) { ints.Add(1); doubles.Add(value); }
        ints.Add(UT.RULE_END_MARKER);
        doubles.Add(UT.RULE_END_MARKER);
        return new SG_Genotype(ints, doubles);
    }

    [TestMethod]
    public void Subdivision_UniformSplit_ByMaxSegmentLength()
    {
        var shape = SingleBeam(3.0);
        var rule = new SG_AutoRule01_3D(new List<string> { "beam" }, maxSegLen: 1.0, randomizePositions: false);
        var gt = Genes(UT.RULE010_MARKER, rule.GetChromosomeLength(shape), 0.5);

        string msg = rule.RuleOperation(ref shape, ref gt);

        Assert.IsFalse(msg.Contains("wrong marker"), msg);
        Assert.AreEqual(3, shape.Elems.Count);
        Assert.AreEqual(4, shape.Nodes.Count);
        var xs = shape.Nodes.Select(n => n.Pt.X).OrderBy(x => x).ToList();
        for (int k = 0; k <= 3; k++)
            Assert.AreEqual(k * 1.0, xs[k], 1e-9);
        Assert.AreEqual(3.0, shape.Elems.OfType<SG_Elem1D>().Sum(e => e.Crv.GetLength()), 1e-9);
    }

    [TestMethod]
    public void Subdivision_GeneChoosesSegmentCount()
    {
        // 3 m beam, segments between 1.0 and 1.5 m long → 2 or 3 segments, picked by gene 0.
        foreach (var (gene, expected) in new[] { (0.1, 2), (0.9, 3) })
        {
            var shape = SingleBeam(3.0);
            var rule = new SG_AutoRule01_3D(new List<string> { "beam" }, maxSegLen: 1.5, randomizePositions: false, minSegLen: 1.0);
            var gt = Genes(UT.RULE010_MARKER, rule.GetChromosomeLength(shape), gene);

            rule.RuleOperation(ref shape, ref gt);

            Assert.AreEqual(expected, shape.Elems.Count, $"gene {gene}");
        }
    }

    [TestMethod]
    public void Rule_WithoutItsGeneSegment_ReportsWrongMarker()
    {
        var shape = SingleBeam(3.0);
        var rule = new SG_AutoRule01_3D(new List<string> { "beam" }, maxSegLen: 1.0);
        var gt = Genes(UT.RULE020_MARKER, 11, 0.5); // genes for another rule only

        string msg = rule.RuleOperation(ref shape, ref gt);

        StringAssert.Contains(msg, "wrong marker");
        Assert.AreEqual(1, shape.Elems.Count, "shape must stay unchanged");
    }
}

[TestClass]
public class RuleMessageTests
{
    [TestMethod]
    public void OnlyRealRuleProblemsBecomeWarnings()
    {
        Assert.IsTrue(ShapeGrammar3D.Classes.StructuralEvaluator.IsRuleProblem("Autorule010_3D - wrong marker"));
        Assert.IsTrue(ShapeGrammar3D.Classes.StructuralEvaluator.IsRuleProblem("AutoRule032-3D - 0 struts/columns matched. "));
        Assert.IsTrue(ShapeGrammar3D.Classes.StructuralEvaluator.IsRuleProblem("SG_AutoRule_02_3D: 0 struts at 0/88 eligible nodes"));
        Assert.IsFalse(ShapeGrammar3D.Classes.StructuralEvaluator.IsRuleProblem("SG_AutoRule_02_3D: 70 struts at 70/88 eligible nodes"));
        Assert.IsFalse(ShapeGrammar3D.Classes.StructuralEvaluator.IsRuleProblem("SG_AutoRule_02_3D: 10 struts at 10/88 eligible nodes"));
        Assert.IsFalse(ShapeGrammar3D.Classes.StructuralEvaluator.IsRuleProblem(null));
    }
}
