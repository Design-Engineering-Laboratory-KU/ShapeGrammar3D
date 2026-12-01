using Rhino.Geometry;
using ShapeGrammar3D.Classes.Rules;

namespace ShapeGrammar3D.UnitTests;

[TestClass]
public class BraceRuleTests
{
    /// <summary>
    /// The brace rules (06x) measure ties along the pair's First curve. First must follow
    /// the geometry, not the object hash code, or the same genes give different braces
    /// from one run to the next.
    /// </summary>
    [TestMethod]
    public void CurvePairKey_OrdersByGeometry_NotByCreationOrHash()
    {
        for (int trial = 0; trial < 20; trial++)
        {
            // create the "later" curve first so object identity says nothing about the order
            Curve right = new LineCurve(new Point3d(5, 0, 0), new Point3d(5, 10, 0));
            Curve left = new LineCurve(new Point3d(0, 0, 0), new Point3d(0, 10, 0));

            var k1 = new Rule06xHelper.CurvePairKey(right, left);
            var k2 = new Rule06xHelper.CurvePairKey(left, right);

            Assert.AreSame(left, k1.First);
            Assert.AreSame(right, k1.Second);
            Assert.AreEqual(k1, k2);
            Assert.AreEqual(k1.GetHashCode(), k2.GetHashCode());
        }
    }

    [TestMethod]
    public void CurvePairKey_SameStart_UsesEndPoint()
    {
        Curve up = new LineCurve(new Point3d(0, 0, 0), new Point3d(0, 0, 3));
        Curve along = new LineCurve(new Point3d(0, 0, 0), new Point3d(4, 0, 0));
        var k = new Rule06xHelper.CurvePairKey(along, up);
        Assert.AreSame(up, k.First); // end X 0 < 4
    }
}
