using Rhino.Geometry;
using ShapeGrammar3D.Classes;

namespace ShapeGrammar3D.UnitTests;

[TestClass]
public class SettingsTests
{
    [TestMethod]
    public void Gravity_DefaultsToMinusZ()
    {
        var s = new GrammarInterpreterSettings();
        Assert.AreEqual(new Vector3d(0, 0, -1), s.GravityDir);
        Assert.AreEqual(new Vector3d(0, 0, -1), s.Sanitize().GravityDir);
    }

    [TestMethod]
    public void Gravity_IsUnitizedBySanitize()
    {
        var s = new GrammarInterpreterSettings { GravityDir = new Vector3d(0, 0, -9.81) }.Sanitize();
        Assert.AreEqual(1.0, s.GravityDir.Length, 1e-12);
        Assert.AreEqual(-1.0, s.GravityDir.Z, 1e-12);
    }

    [TestMethod]
    public void Gravity_ZeroVectorFallsBackToMinusZ()
    {
        var s = new GrammarInterpreterSettings { GravityDir = Vector3d.Zero }.Sanitize();
        Assert.AreEqual(new Vector3d(0, 0, -1), s.GravityDir);
    }
}
