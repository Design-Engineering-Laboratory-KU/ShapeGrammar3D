using System;
using System.Collections.Generic;
using System.Linq;

namespace ShapeGrammar3D.Classes
{
    /// <summary>
    /// Multi-Objective Genetic Algorithm using NSGA-II.
    /// Supports 2 or 3 objectives with non-dominated sorting,
    /// crowding distance, and Pareto-based selection.
    /// All objectives are minimized.
    /// </summary>
    [Serializable]
    public class SG_MOGA
    {
        // ── Configuration ────────────────────────────────────────────────
        public int PopulationSize { get; set; } = 100;
        public int NumGenerations { get; set; } = 50;
        public double MutationProbability { get; set; } = 0.10;
        public double CrossoverProbability { get; set; } = 0.9;
        public double EliteProbability { get; set; } = 0.1;
        public double BlxAlpha { get; set; } = 0.3;
        public int NumObjectives { get; set; } = 2;

        [NonSerialized] private Random _rng = new Random();

        /// <summary>
        /// Random source for every stochastic step. Set a seeded generator for reproducible runs.
        /// </summary>
        public Random Rng
        {
            get => _rng ??= new Random();
            set => _rng = value ?? new Random();
        }

        // ── State ────────────────────────────────────────────────────────
        private int _currentGeneration;
        private List<GAIndividual> _previousParents;
        private List<int> _chromosomeTemplateLengths = new List<int>();
        private List<int> _ruleMarkersTemplate = new List<int>();

        public int CurrentGeneration => _currentGeneration;
        public void IncrementGeneration() => _currentGeneration++;

        public SG_MOGA()
        {
            _currentGeneration = 0;
            _previousParents = null;
        }

        // ══════════════════════════════════════════════════════════════════
        //  Initial population (mirrors SG_GA logic with stratified activation)
        // ══════════════════════════════════════════════════════════════════

        public List<GAIndividual> CreateInitialGeneration(
            int populationCount,
            List<int> chromosomeLengths,
            List<int> ruleMarkers)
        {
            var generation = GAOperators.CreateStratifiedPopulation(populationCount, chromosomeLengths, ruleMarkers, Rng);
            _chromosomeTemplateLengths = new List<int>(chromosomeLengths);
            _ruleMarkersTemplate = new List<int>(ruleMarkers);
            return generation;
        }

        // ══════════════════════════════════════════════════════════════════
        //  NSGA-II main loop
        // ══════════════════════════════════════════════════════════════════

        /// <summary>
        /// Processes evaluated individuals using NSGA-II.
        /// On the first call, the evaluated population is sorted and offspring are generated.
        /// On subsequent calls, previously stored parents are combined with the newly
        /// evaluated offspring (2N pool), then the best N are selected by non-domination
        /// rank and crowding distance, and a new N offspring are generated.
        /// </summary>
        public List<GAIndividual> ProcessEvaluatedIndividuals(List<GAIndividual> evaluated)
        {
            List<GAIndividual> combined;
            if (_previousParents != null && _previousParents.Count > 0)
            {
                combined = new List<GAIndividual>(_previousParents.Count + evaluated.Count);
                combined.AddRange(_previousParents);
                combined.AddRange(evaluated);
            }
            else
            {
                combined = new List<GAIndividual>(evaluated);
            }

            var fronts = NonDominatedSort(combined);
            foreach (var front in fronts)
                CalculateCrowdingDistance(front);

            List<GAIndividual> nextParents = SelectNextGeneration(fronts, PopulationSize);
            _previousParents = nextParents.Select(i => i.Clone()).ToList();

            List<GAIndividual> offspring = GenerateOffspring(nextParents);
            return offspring;
        }

        /// <summary>
        /// Returns the current Pareto-optimal parent archive (set after ProcessEvaluatedIndividuals).
        /// Useful for outputting final Pareto front.
        /// </summary>
        public List<GAIndividual> GetCurrentParents()
        {
            return _previousParents ?? new List<GAIndividual>();
        }

        // ══════════════════════════════════════════════════════════════════
        //  Non-dominated sorting
        // ══════════════════════════════════════════════════════════════════

        public List<List<GAIndividual>> NonDominatedSort(List<GAIndividual> population)
        {
            int n = population.Count;
            int[] dominationCount = new int[n];
            var dominated = new List<int>[n];

            for (int i = 0; i < n; i++)
                dominated[i] = new List<int>();

            var firstFront = new List<int>();

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    int cmp = CompareDominance(population[p], population[q]);
                    if (cmp == 1)
                    {
                        dominated[p].Add(q);
                        dominationCount[q]++;
                    }
                    else if (cmp == -1)
                    {
                        dominated[q].Add(p);
                        dominationCount[p]++;
                    }
                }

                if (dominationCount[p] == 0)
                {
                    population[p].Rank = 0;
                    firstFront.Add(p);
                }
            }

            var indexFronts = new List<List<int>> { firstFront };
            int fi = 0;

            while (indexFronts[fi].Count > 0)
            {
                var nextFront = new List<int>();
                foreach (int p in indexFronts[fi])
                {
                    foreach (int q in dominated[p])
                    {
                        dominationCount[q]--;
                        if (dominationCount[q] == 0)
                        {
                            population[q].Rank = fi + 1;
                            nextFront.Add(q);
                        }
                    }
                }
                if (nextFront.Count == 0) break;
                indexFronts.Add(nextFront);
                fi++;
            }

            var result = new List<List<GAIndividual>>();
            foreach (var front in indexFronts)
                result.Add(front.Select(i => population[i]).ToList());
            return result;
        }

        /// <summary>
        /// Returns 1 if a dominates b, -1 if b dominates a, 0 if neither (all minimized).
        /// </summary>
        private int CompareDominance(GAIndividual a, GAIndividual b)
        {
            if (a.ObjectiveValues.Count == 0 || b.ObjectiveValues.Count == 0)
                return 0;

            bool aBetter = false;
            bool bBetter = false;
            int numObj = Math.Min(Math.Min(a.ObjectiveValues.Count, b.ObjectiveValues.Count), NumObjectives);

            for (int i = 0; i < numObj; i++)
            {
                double va = ClampObjective(a.ObjectiveValues[i]);
                double vb = ClampObjective(b.ObjectiveValues[i]);
                if (va < vb) aBetter = true;
                else if (vb < va) bBetter = true;
            }

            if (aBetter && !bBetter) return 1;
            if (bBetter && !aBetter) return -1;
            return 0;
        }

        private static double ClampObjective(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v == double.MaxValue)
                return 1e18;
            if (v == double.MinValue)
                return -1e18;
            return v;
        }

        // ══════════════════════════════════════════════════════════════════
        //  Crowding distance
        // ══════════════════════════════════════════════════════════════════

        public void CalculateCrowdingDistance(List<GAIndividual> front)
        {
            int n = front.Count;
            if (n <= 2)
            {
                foreach (var ind in front)
                    ind.CrowdingDistance = double.MaxValue;
                return;
            }

            foreach (var ind in front)
                ind.CrowdingDistance = 0.0;

            int numObj = NumObjectives;
            if (front[0].ObjectiveValues.Count < numObj)
                numObj = front[0].ObjectiveValues.Count;

            for (int m = 0; m < numObj; m++)
            {
                var sorted = front.OrderBy(ind => ClampObjective(ind.ObjectiveValues[m])).ToList();

                double fMin = ClampObjective(sorted[0].ObjectiveValues[m]);
                double fMax = ClampObjective(sorted[n - 1].ObjectiveValues[m]);
                double range = fMax - fMin;

                sorted[0].CrowdingDistance = double.MaxValue;
                sorted[n - 1].CrowdingDistance = double.MaxValue;

                if (range > 0)
                {
                    for (int i = 1; i < n - 1; i++)
                    {
                        if (sorted[i].CrowdingDistance < double.MaxValue)
                        {
                            sorted[i].CrowdingDistance +=
                                (ClampObjective(sorted[i + 1].ObjectiveValues[m])
                                 - ClampObjective(sorted[i - 1].ObjectiveValues[m]))
                                / range;
                        }
                    }
                }
            }
        }

        // ══════════════════════════════════════════════════════════════════
        //  NSGA-II environmental selection (fill next generation front-by-front)
        // ══════════════════════════════════════════════════════════════════

        private List<GAIndividual> SelectNextGeneration(
            List<List<GAIndividual>> fronts, int targetSize)
        {
            var selected = new List<GAIndividual>();

            foreach (var front in fronts)
            {
                if (selected.Count + front.Count <= targetSize)
                {
                    selected.AddRange(front.Select(i => i.Clone()));
                }
                else
                {
                    int remaining = targetSize - selected.Count;
                    var sortedByCrowding = front
                        .OrderByDescending(i => i.CrowdingDistance)
                        .ToList();
                    selected.AddRange(sortedByCrowding.Take(remaining).Select(i => i.Clone()));
                    break;
                }
            }

            return selected;
        }

        // ══════════════════════════════════════════════════════════════════
        //  Offspring generation
        // ══════════════════════════════════════════════════════════════════

        private List<GAIndividual> GenerateOffspring(List<GAIndividual> parents)
        {
            var offspring = new List<GAIndividual>();
            int targetSize = parents.Count;

            int numPairs = (int)(targetSize * CrossoverProbability) / 2;
            for (int i = 0; i < numPairs; i++)
            {
                GAIndividual p1 = TournamentSelect(parents);
                GAIndividual p2 = TournamentSelect(parents);

                var (child1, child2) = GAOperators.Recombine(p1, p2, BlxAlpha, Rng);
                offspring.Add(child1);
                offspring.Add(child2);
            }

            EnsureTemplatesFromPopulation(parents);
            int numMutated = (int)(targetSize * MutationProbability);
            if (numMutated > 0 && _chromosomeTemplateLengths.Count > 0)
            {
                var mutated = CreateInitialGeneration(numMutated, _chromosomeTemplateLengths, _ruleMarkersTemplate);
                offspring.AddRange(mutated);
            }

            while (offspring.Count < targetSize)
                offspring.Add(TournamentSelect(parents).Clone());

            if (offspring.Count > targetSize)
                offspring = offspring.Take(targetSize).ToList();

            return offspring;
        }

        /// <summary>
        /// Binary tournament: prefer lower rank, then higher crowding distance.
        /// </summary>
        private GAIndividual TournamentSelect(List<GAIndividual> population)
        {
            int sampleSize = Math.Min(3, population.Count);
            var tournament = GAOperators.Sample(population, sampleSize, Rng);

            return tournament
                .OrderBy(i => i.Rank)
                .ThenByDescending(i => i.CrowdingDistance)
                .First();
        }

        // ══════════════════════════════════════════════════════════════════
        //  Utilities
        // ══════════════════════════════════════════════════════════════════

        private void EnsureTemplatesFromPopulation(List<GAIndividual> individuals)
        {
            if (individuals == null || individuals.Count == 0) return;
            if (_chromosomeTemplateLengths != null && _chromosomeTemplateLengths.Count > 0) return;

            (_chromosomeTemplateLengths, _ruleMarkersTemplate) = GAOperators.ParseSegments(individuals[0].Chromosome);
        }
    }
}
