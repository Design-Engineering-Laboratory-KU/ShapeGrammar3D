using Rhino.Geometry;
using System.Drawing;

namespace ShapeGrammar3D.Components
{
    /// <summary>
    /// A text label drawn in the viewport by the chart components
    /// (GI_ConvergenceAssembly, GI_ParetoAssembly).
    /// </summary>
    internal struct GraphLabel
    {
        public Point3d Position;
        public string Text;
        public Vector3d XDir;
        public Vector3d YDir;
        public double Height;
        public Color Color;
    }
}
