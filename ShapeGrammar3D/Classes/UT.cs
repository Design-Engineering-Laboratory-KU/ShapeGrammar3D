using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Grasshopper.Kernel;
using Rhino.Geometry;

using ShapeGrammar3D.Classes.Elements;
using ShapeGrammar3D.Classes.Rules;
using ShapeGrammar3D.Classes.Toolbox;


namespace ShapeGrammar3D.Classes
{
    public class UT
    {
        public static double PRES = 0.001;

        public static double MIN_SEG_LEN = 1.0;

        public static int RULE_END_MARKER = -999;

        public static int RULE010_MARKER = -10;
        public static int RULE011_MARKER = -11;
        public static int RULE012_MARKER = -12;
        public static int RULE020_MARKER = -20;
        public static int RULE030_MARKER = -30;
        public static int RULE031_MARKER = -31;
        public static int RULE032_MARKER = -32;
        public static int RULE040_MARKER = -40;
        public static int RULE041_MARKER = -41;
        public static int RULE050_MARKER = -50;
        public static int RULE051_MARKER = -51;
        public static int RULE060_MARKER = -60;
        public static int RULE061_MARKER = -61;
        public static int RULE062_MARKER = -62;
        public static int RULE063_MARKER = -63;
        public static int RULE064_MARKER = -64;
        public static int RULE_INITSHAPE_MARKER = -5;

        public static string CAT = "StructuralGrammar";
        public static string GR_PARAM = "00. Param";
        public static string GR_MAT = "01. Material";
        public static string GR_SEC = "02. Section";
        public static string GR_ELM = "03. Element";
        public static string GR_SUP = "04. Support";
        public static string GR_LD = "05. Load";
        public static string GR_ASSEM = "06. Assembly";
        public static string GR_RLS = "07. Rules";
        public static string GR_INT = "08. Interpreter";
        public static string GR_DATA_PREVIEW = "09. Data Preview";
        public static string GR_UTIL = "89. Utilities";
        public static string GR_MISC = "99. Misc";


        public static List<T> DeepCopyList<T>(IEnumerable<T> source)
            where T : IDeepCloneable<T>
        {
            return source?.Select(x => x.DeepClone()).ToList();
        }
    }
}
