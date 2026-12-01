using System;
using System.Collections.Generic;
using System.Linq;

namespace ShapeGrammar3D.Classes
{
    /// <summary>
    /// Genetic operators shared by <see cref="SG_GA"/> and <see cref="SG_MOGA"/>.
    /// Every random draw goes through the <see cref="Random"/> passed in, so a run
    /// started from a seeded generator is reproducible.
    /// </summary>
    public static class GAOperators
    {
        /// <summary>
        /// Returns a generator seeded with <paramref name="seed"/> when
        /// <paramref name="fixedSeed"/> is true, otherwise an unseeded one.
        /// </summary>
        public static Random CreateRandom(bool fixedSeed, int seed)
            => fixedSeed ? new Random(seed) : new Random();

        /// <summary>
        /// Per-rule activation probability for the initial population.
        /// <paramref name="t"/> runs 0..1 across the population (stratified activation).
        /// </summary>
        public static double ActivationProbability(int ruleId, double t)
        {
            // Core structural rules (strut count + strut creation): 75% to 85%
            if (ruleId == UT.RULE011_MARKER || ruleId == UT.RULE020_MARKER)
                return 0.75 + 0.10 * t;
            // Secondary structural rules (bars, rule051): 70% to 90%
            if (ruleId == UT.RULE041_MARKER || ruleId == UT.RULE051_MARKER)
                return 0.70 + 0.20 * t;
            // Subdivision: 40% to 70% so struts have enough nodes to attach to
            if (ruleId == UT.RULE010_MARKER)
                return 0.40 + 0.30 * t;
            // Rotation: 45% to 85% so more directions are tried
            if (ruleId == UT.RULE031_MARKER || ruleId == UT.RULE032_MARKER)
                return 0.45 + 0.40 * t;
            // Other rules: 30% to 90%
            return 0.30 + 0.60 * t;
        }

        /// <summary>
        /// Creates <paramref name="populationCount"/> random individuals with stratified,
        /// per-rule activation (see <see cref="ActivationProbability"/>), then shuffles them
        /// to remove the ordering bias.
        /// </summary>
        public static List<GAIndividual> CreateStratifiedPopulation(
            int populationCount, List<int> chromosomeLengths, List<int> ruleMarkers, Random rng)
        {
            if (chromosomeLengths == null) throw new ArgumentNullException(nameof(chromosomeLengths));
            if (ruleMarkers == null) throw new ArgumentNullException(nameof(ruleMarkers));
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            if (chromosomeLengths.Count != ruleMarkers.Count)
                throw new ArgumentException("chromosomeLengths and ruleMarkers must have the same count.");

            var generation = new List<GAIndividual>(Math.Max(0, populationCount));

            for (int cnt = 0; cnt < populationCount; cnt++)
            {
                double t = (double)cnt / Math.Max(1, populationCount - 1);

                var chromosome = new List<int>();
                var chromosomeParam = new List<double>();

                for (int i = 0; i < chromosomeLengths.Count; i++)
                {
                    int len = chromosomeLengths[i];
                    int ruleId = ruleMarkers[i];
                    double activationProb = ActivationProbability(ruleId, t);

                    chromosome.Add(ruleId);
                    chromosomeParam.Add(ruleId);

                    for (int j = 0; j < len; j++)
                    {
                        chromosome.Add(rng.NextDouble() < activationProb ? 1 : 0);
                        chromosomeParam.Add(rng.NextDouble());
                    }

                    chromosome.Add(UT.RULE_END_MARKER);
                    chromosomeParam.Add(UT.RULE_END_MARKER);
                }

                generation.Add(new GAIndividual(chromosome, chromosomeParam));
            }

            Shuffle(generation, rng);
            return generation;
        }

        /// <summary>Fisher–Yates shuffle in place.</summary>
        public static void Shuffle<T>(IList<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>Picks up to <paramref name="count"/> distinct items at random.</summary>
        public static List<T> Sample<T>(IReadOnlyList<T> items, int count, Random rng)
        {
            return items
                .Select(x => (Key: rng.Next(), Item: x))
                .OrderBy(p => p.Key)
                .Take(count)
                .Select(p => p.Item)
                .ToList();
        }

        /// <summary>
        /// Two-point crossover of the integer chromosome. The children start with
        /// their own parent's parameter genes (replaced later by BLX-α).
        /// </summary>
        public static void TwoPointCrossover(
            GAIndividual parent1, GAIndividual parent2, Random rng,
            out GAIndividual child1, out GAIndividual child2)
        {
            int size = parent1.Chromosome.Count;
            if (size < 2)
            {
                child1 = parent1.Clone();
                child2 = parent2.Clone();
                return;
            }

            var chromo1 = new List<int>(parent1.Chromosome);
            var chromo2 = new List<int>(parent2.Chromosome);

            int point1 = rng.Next(1, size);
            int point2 = rng.Next(1, size - 1);
            if (point2 >= point1)
                point2++;
            else
                (point1, point2) = (point2, point1);

            for (int i = point1; i < point2; i++)
                (chromo1[i], chromo2[i]) = (chromo2[i], chromo1[i]);

            child1 = new GAIndividual(chromo1, parent1.ChromosomeParam.ToList());
            child2 = new GAIndividual(chromo2, parent2.ChromosomeParam.ToList());
        }

        /// <summary>
        /// BLX-α crossover of the parameter genes. Genes outside [0, 1] are rule / end
        /// markers; they are copied unchanged.
        /// </summary>
        public static void CrossoverBlxAlpha(
            GAIndividual parent1, GAIndividual parent2, double blxAlpha, Random rng,
            out List<double> child1, out List<double> child2)
        {
            var p1 = parent1.ChromosomeParam;
            var p2 = parent2.ChromosomeParam;

            child1 = new List<double>(p1.Count);
            child2 = new List<double>(p1.Count);

            for (int i = 0; i < p1.Count; i++)
            {
                double a = p1[i];
                if (a < 0 || a > 1 || i >= p2.Count)
                {
                    child1.Add(a);
                    child2.Add(a);
                    continue;
                }

                double b = p2[i];
                double minX = Math.Min(a, b);
                double maxX = Math.Max(a, b);
                double dx = Math.Abs(a - b);

                double minCx = minX - blxAlpha * dx;
                double maxCx = maxX + blxAlpha * dx;

                double gene1 = (maxCx - minCx) * rng.NextDouble() + minCx;
                double gene2 = (maxCx - minCx) * rng.NextDouble() + minCx;

                child1.Add(Math.Clamp(gene1, 0.0, 1.0));
                child2.Add(Math.Clamp(gene2, 0.0, 1.0));
            }
        }

        /// <summary>
        /// Makes the parameter genes match the chromosome length; marker positions
        /// (negative chromosome values) copy the marker, the rest are clamped to [0, 1].
        /// </summary>
        public static List<double> AlignChromosomeParams(GAIndividual owner, List<double> candidateParams)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            int length = owner.Chromosome.Count;
            var result = new List<double>(length);

            for (int i = 0; i < length; i++)
            {
                double value = (candidateParams != null && i < candidateParams.Count)
                    ? candidateParams[i]
                    : 0.5;

                result.Add(owner.Chromosome[i] < 0 ? owner.Chromosome[i] : Math.Clamp(value, 0.0, 1.0));
            }

            return result;
        }

        /// <summary>
        /// Crossover of two parents (two-point on the chromosome, BLX-α on the parameters).
        /// </summary>
        public static (GAIndividual, GAIndividual) Recombine(
            GAIndividual parent1, GAIndividual parent2, double blxAlpha, Random rng)
        {
            TwoPointCrossover(parent1, parent2, rng, out var child1, out var child2);
            CrossoverBlxAlpha(parent1, parent2, blxAlpha, rng, out var params1, out var params2);
            child1.ChromosomeParam = AlignChromosomeParams(child1, params1);
            child2.ChromosomeParam = AlignChromosomeParams(child2, params2);
            return (child1, child2);
        }

        /// <summary>
        /// Recovers per-rule segment lengths and rule markers from a chromosome laid out as
        /// [marker, genes..., END, marker, genes..., END, ...].
        /// </summary>
        public static (List<int> Lengths, List<int> Markers) ParseSegments(List<int> chromosome)
        {
            var lengths = new List<int>();
            var markers = new List<int>();
            if (chromosome == null) return (lengths, markers);

            int i = 0;
            while (i < chromosome.Count)
            {
                markers.Add(chromosome[i]);
                i++;

                int len = 0;
                while (i < chromosome.Count && chromosome[i] != UT.RULE_END_MARKER)
                {
                    len++;
                    i++;
                }

                lengths.Add(len);
                i++; // skip end marker
            }

            return (lengths, markers);
        }
    }
}
