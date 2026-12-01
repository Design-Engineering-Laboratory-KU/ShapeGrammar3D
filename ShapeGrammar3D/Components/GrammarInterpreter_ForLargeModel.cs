using Grasshopper.Kernel;
using Rhino.Geometry;
using ShapeGrammar3D.Classes;
using ShapeGrammar3D.Classes.Rules;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

namespace ShapeGrammar3D.Components
{
    /// <summary>
    /// Large-run interpreter with wired <see cref="SG_Shape"/> seed and automatic rules.
    /// Streams every individual into a single JSON v2 file (settings, genotypes, objectives,
    /// cluster info, per-cluster aggregates). Exposes JSON path + <see cref="LargeRunContext"/>
    /// for <c>GI_LargeJson Reader</c> rebuilds without re-wiring inputs.
    /// </summary>
    public class GrammarInterpreter_ForLargeModel : GH_Component
    {
        public GrammarInterpreter_ForLargeModel()
          : base("Grammar Interpreter Large from SG_Shape", "GI_LargeSg",
              "Large-scale GA with SG_Shape + Autorules. Streams the full run to one JSON file. " +
              "Outputs JSON path and Run Context for GI_LargeJson Reader.",
              UT.CAT, UT.GR_INT)
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("SG_Shape", "SG_Shape", "Initial SG shape seed.", GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Automatic Rules", "Autorules", "Rules for Automatic Interpreter.", GH_ParamAccess.list); // 1
            pManager.AddBooleanParameter("Reset", "Reset", "Reset & run the large analysis.", GH_ParamAccess.item, false); // 2
            pManager.AddParameter(new Param_GrammarInterpreterSettings(), "Settings", "Settings",
                "GA / interpreter settings (population, generations, clusters, metrics, objectives, self-weight, CroSecOpt).",
                GH_ParamAccess.item); // 3
            pManager.AddTextParameter("JSON Folder", "JsonOut",
                "Folder only, or full path ending in .json (full path ignores JSON File). Empty folder = system temp.",
                GH_ParamAccess.item, string.Empty); // 4
            pManager.AddTextParameter("JSON File", "JsonFile",
                "File name (e.g. myrun.json). Empty = GI_LargeSg.json. Same path overwrites existing file.",
                GH_ParamAccess.item, string.Empty); // 5

            pManager[3].Optional = true;
            pManager[4].Optional = true;
            pManager[5].Optional = true;
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddTextParameter("JSON Path", "JSON", "Path of the streamed run JSON (v2). Wire to GI_LargeJson Reader.", GH_ParamAccess.item); // 0
            pManager.AddParameter(new Param_LargeRunContext(), "Run Context", "RunCtx",
                "SG_Shape seed + ordered rules for this run. Wire to GI_LargeJson Reader to rebuild models.",
                GH_ParamAccess.item); // 1
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            SG_Shape iniShape = null;
            var rules = new List<SG_Rule>();
            bool reset = false;
            if (!DA.GetData(0, ref iniShape) || iniShape == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "SG_Shape input is required.");
                DA.SetData(0, string.Empty);
                DA.SetData(1, null);
                return;
            }

            if (!DA.GetDataList(1, rules)) return;
            DA.GetData(2, ref reset);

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
                DA.SetData(0, string.Empty);
                DA.SetData(1, new GH_LargeRunContext(idleContext));
                return;
            }

            var settings = GetSettingsOrDefault(DA, 3);

            string jsonFolderOrFile = string.Empty;
            DA.GetData(4, ref jsonFolderOrFile);
            string jsonFileName = string.Empty;
            DA.GetData(5, ref jsonFileName);

            var orderedRules = StructuralEvaluator.EnsureInitShapeFirst(rules);
            string runId = Guid.NewGuid().ToString("N").Substring(0, 8);
            string jsonPath = GrammarInterpreterJsonPath.Resolve(jsonFolderOrFile, jsonFileName, "GI_LargeSg.json");

            if (settings.FixedSeed)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark,
                    string.Format("Fixed seed {0}: the run is reproducible.", settings.Seed));

            LargeRunEngine.Result result;
            try
            {
                result = LargeRunEngine.Run(iniShape, orderedRules, settings, runId, jsonPath, ReportFirstGeneration);
            }
            catch (Exception ex)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "GI_LargeSg failed: " + ex.Message);
                DA.SetData(0, string.Empty);
                DA.SetData(1, new GH_LargeRunContext(new LargeRunContext
                {
                    IniShape = iniShape,
                    Rules = orderedRules,
                    JsonPath = string.Empty,
                    RunId = runId
                }));
                return;
            }

            DA.SetData(0, result.JsonPath);
            DA.SetData(1, new GH_LargeRunContext(new LargeRunContext
            {
                IniShape = iniShape,
                Rules = orderedRules,
                JsonPath = result.JsonPath,
                RunId = runId
            }));

            AddRuntimeMessage(GH_RuntimeMessageLevel.Remark,
                string.Format("GI_LargeSg run {0} finished in {1:F1}s — {2}",
                    runId, result.Elapsed.TotalSeconds, string.IsNullOrEmpty(result.JsonPath) ? "(none)" : result.JsonPath));
        }

        private GrammarInterpreterSettings GetSettingsOrDefault(IGH_DataAccess DA, int index)
        {
            GH_GrammarInterpreterSettings ghSettings = null;
            var settings = DA.GetData(index, ref ghSettings) && ghSettings?.Value != null
                ? ghSettings.Value.Clone()
                : LargeRunEngine.DefaultSettings();
            return settings.Sanitize();
        }

        private void ReportFirstGeneration(List<string> warnings, List<string> remarks)
        {
            foreach (var w in warnings) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, w);
            foreach (var r in remarks) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, r);
        }

        protected override Bitmap Icon => Properties.Resources.icons_CAT_Interpreter;

        public override Guid ComponentGuid => new Guid("A7B8C9D0-E1F2-4A3B-8C5D-6E7F8A9B0C1D");
    }
}
