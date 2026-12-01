using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Rhino.Geometry;
using ShapeGrammar3D.Classes.Rules;

namespace ShapeGrammar3D.Classes
{
    /// <summary>
    /// The GA loop shared by the large-run interpreters (GI_LargeSg and GI_LargeBnd):
    /// evaluate a generation, cluster it, stream it to JSON, and breed the next one.
    /// One <see cref="Random"/> (seeded when <see cref="GrammarInterpreterSettings.FixedSeed"/>
    /// is true) drives every random step, so a seeded run is reproducible.
    /// </summary>
    public static class LargeRunEngine
    {
        public sealed class Result
        {
            public string JsonPath { get; set; } = string.Empty;
            public TimeSpan Elapsed { get; set; }
            public long IndividualsRecorded { get; set; }
        }

        /// <summary>Settings used when no GI_Settings object is wired in.</summary>
        public static GrammarInterpreterSettings DefaultSettings()
        {
            return new GrammarInterpreterSettings
            {
                PopulationSize = 1000,
                Generations = 100,
                Clusters = 10,
                MutationProb = 0.10,
                CrossoverProb = 0.9,
                EliteProb = 0.1,
                TopologyMetrics = new List<int> { 0 },
                ShapeMetrics = new List<int> { 0 },
                GravityDir = new Vector3d(0, 0, -1)
            };
        }

        public static FeasibilitySettings FeasibilityFrom(GrammarInterpreterSettings s)
        {
            return new FeasibilitySettings
            {
                WDang = s.DanglingWeight,
                WAng = s.AngleWeight,
                WLen = s.LengthWeight,
                WIntersect = s.IntersectionWeight,
                WRepet = s.RepetWeight,
                WDup = s.DuplicateWeight,
                AngleMinDeg = s.AngleMinDeg,
                AngleOptDeg = s.AngleOptDeg,
                LenTooShort = s.LenTooShort,
                LenOptLow = s.LenOptLow,
                LenOptHigh = s.LenOptHigh,
                LenTooLong = s.LenTooLong
            };
        }

        /// <summary>Single-objective GA, also used for k-means clustering in multi-objective runs.</summary>
        public static SG_GA CreateClusterer(GrammarInterpreterSettings s, Random rng)
        {
            return new SG_GA
            {
                PopulationSize = s.PopulationSize,
                NumGenerations = s.Generations,
                NumClusters = s.Clusters,
                MutationProbability = s.MutationProb,
                CrossoverProbability = s.CrossoverProb,
                EliteProbability = s.EliteProb,
                Maximize = false,
                InitialBoost = 6,
                BlxAlpha = 0.3,
                TopoWeight = s.TopologyWeight,
                ShapeWeight = s.ShapeWeight,
                FitnessWeight = s.FitnessWeight,
                KMeansMaxIterations = s.KMeansIterations,
                ReclusterInterval = s.ReclusterInterval,
                MetricDomains = s.MetricDomains != null && s.MetricDomains.Count > 0 ? new List<Interval>(s.MetricDomains) : null,
                ClusterEliteCount = s.ClusterElite,
                RetainEvaluatedHistory = false,
                Rng = rng
            };
        }

        public static SG_MOGA CreateMoga(GrammarInterpreterSettings s, Random rng)
        {
            return new SG_MOGA
            {
                PopulationSize = s.PopulationSize,
                NumGenerations = s.Generations,
                MutationProbability = s.MutationProb,
                CrossoverProbability = s.CrossoverProb,
                EliteProbability = s.EliteProb,
                BlxAlpha = 0.3,
                NumObjectives = s.NumObjectives,
                Rng = rng
            };
        }

        /// <summary>
        /// Runs the whole GA and streams it to <paramref name="jsonPath"/>.
        /// <paramref name="firstGenerationMessages"/> receives the warnings and remarks of
        /// generation 0 (rule errors, load/support diagnostics). Exceptions propagate.
        /// </summary>
        public static Result Run(
            SG_Shape iniShape,
            List<SG_Rule> orderedRules,
            GrammarInterpreterSettings settings,
            string runId,
            string jsonPath,
            Action<List<string>, List<string>> firstGenerationMessages = null)
        {
            if (iniShape == null) throw new ArgumentNullException(nameof(iniShape));
            if (orderedRules == null) throw new ArgumentNullException(nameof(orderedRules));
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            var feas = FeasibilityFrom(settings);
            bool isMultiObjective = settings.NumObjectives > 1;

            var rng = settings.CreateRandom();
            var ga = CreateClusterer(settings, rng);
            var moga = CreateMoga(settings, rng);

            List<int> chromosomeLengths = StructuralEvaluator.GetChromosomeLengths(orderedRules, iniShape);
            List<int> ruleMarkers = orderedRules.Select(r => r.RuleMarker).ToList();

            List<GAIndividual> currentPopulation = isMultiObjective
                ? moga.CreateInitialGeneration(settings.PopulationSize, chromosomeLengths, ruleMarkers)
                : ga.CreateInitialGeneration(settings.PopulationSize, chromosomeLengths, ruleMarkers);

            var header = new RunHeader
            {
                RunId = runId,
                StartedAt = DateTime.Now,
                Settings = settings,
                Feasibility = feas,
                Rules = orderedRules,
                ChromosomeLengths = chromosomeLengths,
                RuleMarkers = ruleMarkers,
                TopoMetricLabels = settings.TopologyMetrics.Select(TopologyMetrics.GetLabel).ToList(),
                ShapeMetricLabels = settings.ShapeMetrics.Select(ShapeMetrics.GetLabel).ToList(),
                IniShape = iniShape
            };

            var watch = Stopwatch.StartNew();
            using var store = new LargeRunJsonStore();
            store.Begin(jsonPath, header);

            for (int gen = 0; gen < settings.Generations; gen++)
            {
                bool isLast = gen >= settings.Generations - 1;
                var outcome = StructuralEvaluator.EvaluatePopulation(
                    currentPopulation,
                    iniShape.DeepCopy(),
                    orderedRules,
                    settings,
                    feas,
                    deepCopyOutputs: false,
                    collectOutputs: false);

                if (gen == 0)
                    firstGenerationMessages?.Invoke(outcome.Warnings, outcome.Remarks);

                var evaluatedPop = outcome.EvaluatedPopulation;
                ga.ClusterPopulation(evaluatedPop);

                store.AppendAggregates(evaluatedPop, gen, settings.Clusters);
                store.BeginGeneration(gen);
                foreach (var ind in evaluatedPop) store.AppendIndividual(ind);
                store.EndGeneration();

                if (!isLast)
                {
                    if (isMultiObjective)
                    {
                        currentPopulation = moga.ProcessEvaluatedIndividuals(evaluatedPop);
                        moga.IncrementGeneration();
                        if (settings.ClusterElite > 0)
                            currentPopulation = InjectClusterElites(currentPopulation, evaluatedPop, settings.Clusters, settings.ClusterElite);
                    }
                    else
                    {
                        currentPopulation = ga.ProcessEvaluatedIndividuals(evaluatedPop);
                        ga.IncrementGeneration();
                    }
                }

                ReleaseGenerationReferences(outcome, evaluatedPop, gen, isLast);
            }

            string finalPath = store.Finish();
            watch.Stop();

            return new Result
            {
                JsonPath = finalPath ?? string.Empty,
                Elapsed = watch.Elapsed,
                IndividualsRecorded = store.TotalIndividualsRecorded
            };
        }

        /// <summary>
        /// Multi-objective runs: puts the best <paramref name="count"/> individuals of each
        /// cluster at the front of the offspring so no cluster dies out.
        /// </summary>
        public static List<GAIndividual> InjectClusterElites(List<GAIndividual> offspring, List<GAIndividual> evaluated, int clusters, int count)
        {
            var elites = new List<GAIndividual>();
            for (int c = 0; c < clusters; c++)
                elites.AddRange(evaluated.Where(i => i.ClustGrp == c).OrderBy(i => i.Fitness).Take(count).Select(i => i.Clone()));
            if (elites.Count == 0) return offspring;
            int target = offspring.Count;
            var eliteIds = new HashSet<string>(elites.Select(e => e.Id));
            var result = new List<GAIndividual>(elites);
            result.AddRange(offspring.Where(o => !eliteIds.Contains(o.Id)));
            return result.Take(target).ToList();
        }

        private static void ReleaseGenerationReferences(
            StructuralEvaluator.EvaluationOutcome outcome,
            List<GAIndividual> evaluatedPop,
            int generation,
            bool isLast)
        {
            outcome?.Shapes?.Clear();
            outcome?.Models?.Clear();
            outcome?.Warnings?.Clear();
            outcome?.Remarks?.Clear();
            evaluatedPop?.Clear();

            if (isLast || generation % 5 == 4)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
    }
}
