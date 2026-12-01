using Grasshopper.Kernel;
using Rhino.Geometry;
using ShapeGrammar3D.Classes;
using ShapeGrammar3D.Classes.Rules;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

namespace ShapeGrammar3D.Components
{
    /// <summary>
    /// Large-run interpreter seeded from boundary/init-shape autorule data. The component
    /// runs the GA, streams every individual into a single JSON v2 file
    /// (settings + per-individual genotype/objectives/cluster + per-cluster
    /// aggregates) and exposes only that file path. Designed for runs of
    /// hundreds of thousands of individuals where keeping models in memory
    /// would crash Grasshopper.
    /// </summary>
    public class GrammarInterpreter_LargeFromSgShape : GH_Component
    {
        public GrammarInterpreter_LargeFromSgShape()
          : base("Grammar Interpreter Large from Boundary Shape", "GI_LargeBnd",
              "Large-scale GA without SG_Shape input. First rule must be AutoRule_InitShape_3D. Streams the full run to a single JSON file (settings, genotypes, objectives, cluster info, per-cluster aggregates). Use GI_LargeJson Reader to inspect.",
              UT.CAT, UT.GR_INT)
        {
        }

        protected override void RegisterInputParams(GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Automatic Rules", "Autorules", "Rules for Automatic Interpreter (first rule must be AutoRule_InitShape_3D)", GH_ParamAccess.list); // 0
            pManager.AddBooleanParameter("Reset", "Reset", "Reset & run the large analysis.", GH_ParamAccess.item, false);                                           // 1
            pManager.AddParameter(new Param_GrammarInterpreterSettings(), "Settings", "Settings",
                "GA / interpreter settings (population, generations, clusters, metrics, objectives, self-weight, CroSecOpt).",
                GH_ParamAccess.item);                                                                                                                            // 2
            pManager.AddTextParameter("JSON Folder", "JsonOut",
                "Folder only, or full path ending in .json (full path ignores JSON File). Empty folder = system temp.",
                GH_ParamAccess.item, string.Empty); // 3
            pManager.AddTextParameter("JSON File", "JsonFile",
                "File name (e.g. myrun.json). Empty = GI_LargeBnd.json. Same path overwrites existing file.",
                GH_ParamAccess.item, string.Empty); // 4

            pManager[2].Optional = true;
            pManager[3].Optional = true;
            pManager[4].Optional = true;
        }

        protected override void RegisterOutputParams(GH_OutputParamManager pManager)
        {
            pManager.AddTextParameter("Info", "Info", "Run summary and progress text.", GH_ParamAccess.item); // 0
            pManager.AddTextParameter("JSON Path", "JSON", "Path of the streamed run JSON.", GH_ParamAccess.item); // 1
            pManager.AddParameter(new Param_LargeRunContext(), "Run Context", "RunCtx",
                "Bundle of the SG_Shape seed + ordered rules used by this run. Feed into GI_LargeJson Reader to rebuild models without re-wiring SG_Shape and Autorules.",
                GH_ParamAccess.item); // 2
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            var rules = new List<SG_Rule>();
            bool reset = false;
            if (!DA.GetDataList(0, rules)) return;
            DA.GetData(1, ref reset);

            if (!rules.OfType<SG_AutoRule_InitShape_3D>().Any())
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                    "The first rule must be AutoRule_InitShape_3D (no SG_Shape input is provided).");
                DA.SetData(0, "GI_LargeBnd invalid input: missing AutoRule_InitShape_3D.");
                DA.SetData(1, string.Empty);
                DA.SetData(2, null);
                return;
            }

            var iniShape = new SG_Shape
            {
                Nodes = new List<SG_Node>(),
                Supports = new List<SG_Support>(),
                PointLoads = new List<SG_PointLoad>(),
                LineLoads = new List<SG_LineLoad>()
            };

            // Build the context bundle early so it is always available downstream,
            // even before Reset is toggled (so the reader can prebuild Run Context wires).
            var idleOrderedRules = StructuralEvaluator.EnsureInitShapeFirst(rules);
            var idleContext = new LargeRunContext
            {
                IniShape = iniShape,
                Rules = idleOrderedRules,
                JsonPath = string.Empty,
                RunId = string.Empty
            };

            if (!reset)
            {
                DA.SetData(0, "GI_LargeBnd idle. Toggle Reset true to run.");
                DA.SetData(1, string.Empty);
                DA.SetData(2, new GH_LargeRunContext(idleContext));
                return;
            }

            GH_GrammarInterpreterSettings ghSettings = null;
            var settings = DA.GetData(2, ref ghSettings) && ghSettings?.Value != null
                ? ghSettings.Value.Clone()
                : LargeRunEngine.DefaultSettings();
            settings.Sanitize();

            string jsonFolderOrFile = string.Empty;
            DA.GetData(3, ref jsonFolderOrFile);
            string jsonFileName = string.Empty;
            DA.GetData(4, ref jsonFileName);

            var orderedRules = StructuralEvaluator.EnsureInitShapeFirst(rules);
            string runId = Guid.NewGuid().ToString("N").Substring(0, 8);
            string jsonPath = GrammarInterpreterJsonPath.Resolve(jsonFolderOrFile, jsonFileName, "GI_LargeBnd.json");

            LargeRunEngine.Result result;
            try
            {
                // Rule errors (e.g. wrong marker, 0 struts found) and info-level diagnostics
                // from the first generation: Warnings turn the component orange, Remarks stay white.
                result = LargeRunEngine.Run(iniShape, orderedRules, settings, runId, jsonPath,
                    (warnings, remarks) =>
                    {
                        foreach (var w in warnings) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, w);
                        foreach (var r in remarks) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, r);
                    });
            }
            catch (Exception ex)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "GI_LargeBnd failed: " + ex.Message);
                DA.SetData(0, "GI_LargeBnd failed: " + ex.Message);
                DA.SetData(1, string.Empty);
                DA.SetData(2, new GH_LargeRunContext(new LargeRunContext
                {
                    IniShape = iniShape,
                    Rules = orderedRules,
                    JsonPath = string.Empty,
                    RunId = runId
                }));
                return;
            }

            string finalPath = result.JsonPath;
            FileInfo fi = null;
            try { fi = new FileInfo(finalPath); } catch { fi = null; }
            string fileSizeStr = fi != null && fi.Exists
                ? string.Format("{0:F1} MB", fi.Length / (1024.0 * 1024.0))
                : "?";

            string info = string.Format(
                "GI_LargeBnd run {0}: {1} pop × {2} gen × {3} clusters in {4:F1}s\n" +
                "Individuals streamed: {5}\nJSON: {6} ({7}){8}",
                runId,
                settings.PopulationSize, settings.Generations, settings.Clusters, result.Elapsed.TotalSeconds,
                result.IndividualsRecorded,
                string.IsNullOrEmpty(finalPath) ? "(none)" : finalPath, fileSizeStr,
                settings.FixedSeed ? string.Format("\nFixed seed: {0}", settings.Seed) : string.Empty);

            DA.SetData(0, info);
            DA.SetData(1, finalPath);
            DA.SetData(2, new GH_LargeRunContext(new LargeRunContext
            {
                IniShape = iniShape,
                Rules = orderedRules,
                JsonPath = finalPath,
                RunId = runId
            }));
        }

        protected override Bitmap Icon => Properties.Resources.icons_CAT_Interpreter;
        public override Guid ComponentGuid => new Guid("C22E4CCB-33A2-4827-B66C-58B0B1437F30");
    }
}
