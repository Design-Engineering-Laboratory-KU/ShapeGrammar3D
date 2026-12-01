using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using Rhino;

namespace ShapeGrammar3D.Classes
{
    /// <summary>
    /// Individual represents a single candidate solution in the genetic algorithm.
    /// Contains chromosome (discrete values), chromosome parameters (continuous values),
    /// fitness metrics, and cluster group assignment.
    /// </summary>
    [Serializable]
    public class GAIndividual
    {
        private static int _globalIdCounter = 0;
        private static readonly object _idLock = new object();

        public List<int> Chromosome { get; set; }
        public List<double> ChromosomeParam { get; set; }
        public double Fitness { get; set; }

        /// <summary>All selected topology metric values (one per chosen metric).</summary>
        public List<double> TopoValues { get; set; } = new List<double>();
        /// <summary>All selected shape metric values (one per chosen metric).</summary>
        public List<double> ShpeValues { get; set; } = new List<double>();

        /// <summary>First topology metric value (backward compatibility).</summary>
        public double Topo
        {
            get => TopoValues != null && TopoValues.Count > 0 ? TopoValues[0] : -999;
            set { if (TopoValues == null) TopoValues = new List<double>(); if (TopoValues.Count == 0) TopoValues.Add(value); else TopoValues[0] = value; }
        }

        /// <summary>First shape metric value (backward compatibility).</summary>
        public double Shpe
        {
            get => ShpeValues != null && ShpeValues.Count > 0 ? ShpeValues[0] : -999;
            set { if (ShpeValues == null) ShpeValues = new List<double>(); if (ShpeValues.Count == 0) ShpeValues.Add(value); else ShpeValues[0] = value; }
        }

        /// <summary>Total feasibility violation (weighted sum of all components).</summary>
        public double Feas { get; set; }
        /// <summary>Raw dangling bar penalty [0..1] before weighting.</summary>
        public double VDang { get; set; }
        /// <summary>Raw angle penalty [0..1] before weighting.</summary>
        public double VAng { get; set; }
        /// <summary>Raw length penalty [0..1] before weighting.</summary>
        public double VLen { get; set; }
        public int ClustGrp { get; set; }
        public string Id { get; set; }

        /// <summary>Multi-objective fitness values (one per objective). Used by SG_MOGA / NSGA-II.</summary>
        public List<double> ObjectiveValues { get; set; } = new List<double>();
        /// <summary>Non-domination rank (Pareto front level). 0 = first front. Used by SG_MOGA.</summary>
        public int Rank { get; set; } = -1;
        /// <summary>Crowding distance within a Pareto front. Used by SG_MOGA.</summary>
        public double CrowdingDistance { get; set; } = 0.0;

        public GAIndividual(List<int> chromosome, List<double> chromosomeParam, string id = null)
        {
            Chromosome = new List<int>(chromosome);
            ChromosomeParam = new List<double>(chromosomeParam);
            Fitness = -999;
            TopoValues = new List<double>();
            ShpeValues = new List<double>();
            Feas = 0.0;
            VDang = 0.0;
            ClustGrp = -999;

            if (id == null)
            {
                lock (_idLock)
                {
                    Id = _globalIdCounter.ToString();
                    _globalIdCounter++;
                }
            }
            else
            {
                Id = id;
            }
        }

        /// <summary>
        /// Creates a copy of this individual
        /// </summary>
        public GAIndividual Clone()
        {
            GAIndividual cloned = new GAIndividual(
                new List<int>(Chromosome),
                new List<double>(ChromosomeParam),
                Id);
            cloned.Fitness = Fitness;
            cloned.TopoValues = new List<double>(TopoValues ?? new List<double>());
            cloned.ShpeValues = new List<double>(ShpeValues ?? new List<double>());
            cloned.Feas = Feas;
            cloned.VDang = VDang;
            cloned.VAng = VAng;
            cloned.VLen = VLen;
            cloned.ClustGrp = ClustGrp;
            cloned.ObjectiveValues = new List<double>(ObjectiveValues);
            cloned.Rank = Rank;
            cloned.CrowdingDistance = CrowdingDistance;
            return cloned;
        }

        /// <summary>
        /// Exports chromosome to text format for transmission
        /// </summary>
        public string ExportChromosomeText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("S,");
            sb.Append(Id);
            sb.Append(",");

            // Append chromosome values
            foreach (int gene in Chromosome)
            {
                sb.Append(gene);
                sb.Append(",");
            }

            // Append chromosome parameters
            foreach (double gene in ChromosomeParam)
            {
                sb.Append(gene.ToString("F3"));
                sb.Append(",");
            }

            sb.Append("E,");
            sb.Append(ClustGrp);
            return sb.ToString();
        }

        /// <summary>
        /// Parses chromosome from text format
        /// </summary>
        public static GAIndividual ParseFromText(string text)
        {
            string[] parts = text.Split(',');

            if (parts.Length < 3 || parts[0] != "S")
                return null;

            int eIndex = Array.IndexOf(parts, "E");
            if (eIndex == -1)
                return null;

            string id = parts[1];
            List<int> chromo = new List<int>();
            List<double> param = new List<double>();

            // Parse chromosome and parameters
            int dataStart = 2;
            int dataEnd = eIndex;
            int splitPoint = dataStart + (dataEnd - dataStart) / 2;

            for (int i = dataStart; i < splitPoint; i++)
            {
                int val;
                if (int.TryParse(parts[i], out val))
                    chromo.Add(val);
            }

            for (int i = splitPoint; i < dataEnd; i++)
            {
                double val;
                if (double.TryParse(parts[i], out val))
                    param.Add(val);
            }

            GAIndividual individual = new GAIndividual(chromo, param, id);
            return individual;
        }
    }

    /// <summary>
    /// Genetic Algorithm solver for optimization with clustering support
    /// </summary>
    [Serializable]
    public class SG_GA
    {
        // Configuration constants
        public bool Maximize { get; set; } = false;
        public int PopulationSize { get; set; } = 100;
        public int NumClusters { get; set; } = 7;
        public int InitialBoost { get; set; } = 6;
        public int NumGenerations { get; set; } = 50;
        public double MutationProbability { get; set; } = 0.10;
        public double CrossoverProbability { get; set; } = 0.9;
        public double EliteProbability { get; set; } = 0.1;
        public double BlxAlpha { get; set; } = 0.3;

        // Clustering configuration
        public double TopoWeight { get; set; } = 1.0;
        public double ShapeWeight { get; set; } = 1.0;
        public double FitnessWeight { get; set; } = 0.0;
        public int KMeansMaxIterations { get; set; } = 10;
        public int ReclusterInterval { get; set; } = 0; // 0 = only at generation 0

        /// <summary>
        /// Keep every evaluated individual in memory. Disable for streamed large runs.
        /// </summary>
        public bool RetainEvaluatedHistory { get; set; } = true;

        /// <summary>
        /// Minimum number of best individuals guaranteed to survive per cluster.
        /// Prevents cluster extinction during evolution. 0 = disabled.
        /// </summary>
        public int ClusterEliteCount { get; set; } = 0;

        /// <summary>
        /// User-supplied [min, max] domains for each clustering dimension.
        /// Order: topo metrics first, then shape metrics.
        /// When set, normalization uses (val - min) / (max - min) instead of val / observedMax.
        /// </summary>
        public List<Rhino.Geometry.Interval> MetricDomains { get; set; } = null;

        [NonSerialized] private Random _rng = new Random();

        /// <summary>
        /// Random source for every stochastic step (initial population, selection,
        /// crossover, k-means seeding). Set a seeded generator for reproducible runs.
        /// </summary>
        public Random Rng
        {
            get => _rng ??= new Random();
            set => _rng = value ?? new Random();
        }

        // State variables
        private List<GAIndividual> _currentPopulation;
        private List<double> _bestFits;
        private List<double> _worstFits;
        private GAIndividual _bestOfAll;
        private int _currentGeneration;
        private double[] _topoDenominators;
        private double[] _shapeDenominators;
        private double _fitnessDenominator;

        // Tracking templates for chromosome generation
        private List<int> _chromosomeTemplateLengths = new List<int>();
        private List<int> _ruleMarkersTemplate = new List<int>();

        // Data tracking
        private List<GAIndividual> _allEvaluatedIndividuals;
        private string _outputFilePath;

        // Clustering
        private SimpleKMeans _kmeans;
        private bool _clusteringInitialized;

        public SG_GA()
        {
            _currentPopulation = new List<GAIndividual>();
            _bestFits = new List<double>();
            _worstFits = new List<double>();
            _bestOfAll = null;
            _currentGeneration = 0;
            _allEvaluatedIndividuals = new List<GAIndividual>();
            _outputFilePath = Path.Combine(Path.GetTempPath(),
                string.Format("GA_output_{0:yyyy-MM-dd_HH-mm-ss}.csv", DateTime.Now));
        }

        /// <summary>
        /// Creates initial generation with random chromosome values
        /// </summary>
        /// 
        
        
        public List<GAIndividual> CreateInitialGeneration(int populationCount, List<int> chromosomeLengths)
        {
            List<GAIndividual> generation = new List<GAIndividual>();

            for (int cnt = 0; cnt < populationCount; cnt++)
            {
                List<int> chromosome = new List<int>();
                List<double> chromosomeParam = new List<double>();

                for (int i = 0; i < chromosomeLengths.Count; i++)
                {
                    int len = chromosomeLengths[i];
                    int ruleId = GetRuleId(i); // Map rule indices

                    chromosome.Add(ruleId);
                    chromosomeParam.Add(ruleId);

                    for (int j = 0; j < len; j++)
                    {
                        chromosome.Add(Rng.Next(0, 2));
                        chromosomeParam.Add(Rng.NextDouble());
                    }

                    chromosome.Add(-999);
                    chromosomeParam.Add(-999);
                }

                generation.Add(new GAIndividual(chromosome, chromosomeParam));
            }

            return generation;
        }
        

        /// <summary>
        /// Creates the initial generation with explicit rule markers, using stratified
        /// per-rule activation (see <see cref="GAOperators.ActivationProbability"/>).
        /// The population is shuffled after generation to avoid ordering bias.
        /// </summary>
        public List<GAIndividual> CreateInitialGeneration(int populationCount, List<int> chromosomeLengths, List<int> ruleMarkers)
        {
            var generation = GAOperators.CreateStratifiedPopulation(populationCount, chromosomeLengths, ruleMarkers, Rng);
            _chromosomeTemplateLengths = new List<int>(chromosomeLengths);
            _ruleMarkersTemplate = new List<int>(ruleMarkers);
            return generation;
        }

        /// <summary>
        /// Maps rule index to rule ID (from Python code)
        /// </summary>
        private int GetRuleId(int index)
        {
            if (index == 0) return -10;
            if (index == 1) return -11;
            if (index == 2) return -20;
            if (index == 3) return -30;
            if (index == 4) return -31;
            if (index == 5) return -41;
            if (index == 6) return -51;
            if (index == 7) return -60;
            if (index == 8) return -61;
            return -(index + 1);
        }

        /// <summary>
        /// Performs one generation of genetic algorithm
        /// </summary>
        public List<GAIndividual> SolveOneGeneration(List<GAIndividual> individuals)
        {
            if (individuals.Count == 0)
                return new List<GAIndividual>();

            List<GAIndividual> previousGeneration = individuals.Select(i => i.Clone()).ToList();
            int clustGroup = individuals[0].ClustGrp;
            int popSize = individuals.Count;

            // Step 1: Evaluate fitness
            GAIndividual best = FindBest(individuals);
            GAIndividual worst = FindWorst(individuals);

            _bestFits.Add(best.Fitness);
            _worstFits.Add(worst.Fitness);

            double mean = individuals.Average(i => i.Fitness);

            if (_bestOfAll == null)
                _bestOfAll = best.Clone();
            else if (Maximize && best.Fitness > _bestOfAll.Fitness)
                _bestOfAll = best.Clone();
            else if (!Maximize && best.Fitness < _bestOfAll.Fitness)
                _bestOfAll = best.Clone();

            System.Diagnostics.Debug.WriteLine(
                string.Format("Generation {0}, Cluster {1}: Best: {2:F3}, Worst: {3:F3}, Mean: {4:F3}",
                    _currentGeneration, clustGroup, best.Fitness, worst.Fitness, mean));

            List<GAIndividual> newGeneration = new List<GAIndividual>();

            // Step 2: Elitism - preserve best evaluated individuals (at least 1)
            int numElites = Math.Max(1, (int)(popSize * EliteProbability));
            List<GAIndividual> elites = SelectElite(individuals, numElites);
            newGeneration.AddRange(elites);

            // Step 3: Crossover - create offspring from evaluated parents
            int numChildren = (int)(popSize * CrossoverProbability);
            List<GAIndividual> children = Crossover(individuals, numChildren);
            newGeneration.AddRange(children);

            // Step 4: Mutation - inject fresh random individuals for diversity
            EnsureTemplatesFromPopulation(individuals);
            int numMutated = (int)(popSize * MutationProbability);
            List<int> mutLengths = _chromosomeTemplateLengths.Count > 0 ? _chromosomeTemplateLengths : new List<int> { 1 };
            List<int> mutMarkers = (_ruleMarkersTemplate.Count == mutLengths.Count && mutLengths.Count > 0)
                ? _ruleMarkersTemplate
                : mutLengths.Select((_, idx) => GetRuleId(idx)).ToList();
            if (numMutated > 0)
            {
                List<GAIndividual> mutated = CreateInitialGeneration(numMutated, mutLengths, mutMarkers);
                newGeneration.AddRange(mutated);
            }

            // Step 5: Fill remaining spots via tournament on EVALUATED population only
            if (newGeneration.Count < popSize)
            {
                int remaining = popSize - newGeneration.Count;
                List<GAIndividual> tournamentSelected = SelectTournament(individuals, remaining);
                newGeneration.AddRange(tournamentSelected);
            }

            // Trim to exact population size (elites are at the front, so they survive)
            if (newGeneration.Count > popSize)
                newGeneration = newGeneration.Take(popSize).ToList();

            // Assign cluster group
            foreach (GAIndividual individual in newGeneration)
            {
                individual.ClustGrp = clustGroup;
            }

            return newGeneration.Count > 0 ? newGeneration : previousGeneration;
        }

        /// <summary>
        /// Performs clustering on population based on weighted topology, shape, and fitness metrics.
        /// When <see cref="MetricDomains"/> is set, normalization uses (val - min) / (max - min).
        /// Otherwise falls back to val / observedMax.
        /// </summary>
        public void ClusterPopulation(List<GAIndividual> individuals)
        {
            if (individuals.Count == 0)
                return;

            int numTopo = individuals[0].TopoValues?.Count ?? 0;
            int numShpe = individuals[0].ShpeValues?.Count ?? 0;
            bool useFitness = FitnessWeight > 0;
            int dims = numTopo + numShpe + (useFitness ? 1 : 0);

            if (dims == 0) dims = 1;

            bool hasDomains = MetricDomains != null && MetricDomains.Count >= numTopo + numShpe;

            double[] topoMaxes = new double[numTopo];
            double[] shpeMaxes = new double[numShpe];

            if (!hasDomains)
            {
                for (int d = 0; d < numTopo; d++)
                {
                    double mx = individuals.Max(ind => ind.TopoValues != null && ind.TopoValues.Count > d ? ind.TopoValues[d] : 0);
                    topoMaxes[d] = mx > 0 ? mx : 1.0;
                }
                for (int d = 0; d < numShpe; d++)
                {
                    double mx = individuals.Max(ind => ind.ShpeValues != null && ind.ShpeValues.Count > d ? ind.ShpeValues[d] : 0);
                    shpeMaxes[d] = mx > 0 ? mx : 1.0;
                }
            }

            double fitnessMax = individuals
                .Select(ind => ind.Fitness)
                .Where(f => !double.IsInfinity(f) && !double.IsNaN(f)
                         && f != double.MaxValue && f != double.MinValue)
                .DefaultIfEmpty(1.0)
                .Max();
            if (fitnessMax <= 0) fitnessMax = 1.0;

            bool shouldInitialize = !_clusteringInitialized || _kmeans == null;

            if (shouldInitialize)
            {
                _topoDenominators = (double[])topoMaxes.Clone();
                _shapeDenominators = (double[])shpeMaxes.Clone();
                _fitnessDenominator = fitnessMax;
                _kmeans = new SimpleKMeans(NumClusters, Rng);
            }

            List<double[]> dataPoints = new List<double[]>(individuals.Count);
            for (int i = 0; i < individuals.Count; i++)
            {
                double[] pt = new double[dims];
                int idx = 0;

                for (int d = 0; d < numTopo; d++)
                {
                    double val = (individuals[i].TopoValues != null && individuals[i].TopoValues.Count > d)
                        ? individuals[i].TopoValues[d] : 0;

                    if (hasDomains)
                    {
                        var dom = MetricDomains[d];
                        double range = dom.Max - dom.Min;
                        pt[idx++] = range > 0
                            ? (val - dom.Min) / range * TopoWeight
                            : 0;
                    }
                    else
                    {
                        double denom = (_topoDenominators != null && _topoDenominators.Length > d && _topoDenominators[d] > 0)
                            ? _topoDenominators[d] : 1.0;
                        pt[idx++] = val / denom * TopoWeight;
                    }
                }

                for (int d = 0; d < numShpe; d++)
                {
                    double val = (individuals[i].ShpeValues != null && individuals[i].ShpeValues.Count > d)
                        ? individuals[i].ShpeValues[d] : 0;

                    if (hasDomains)
                    {
                        var dom = MetricDomains[numTopo + d];
                        double range = dom.Max - dom.Min;
                        pt[idx++] = range > 0
                            ? (val - dom.Min) / range * ShapeWeight
                            : 0;
                    }
                    else
                    {
                        double denom = (_shapeDenominators != null && _shapeDenominators.Length > d && _shapeDenominators[d] > 0)
                            ? _shapeDenominators[d] : 1.0;
                        pt[idx++] = val / denom * ShapeWeight;
                    }
                }

                if (useFitness)
                {
                    double f = individuals[i].Fitness;
                    if (!double.IsInfinity(f) && !double.IsNaN(f)
                        && f != double.MaxValue && f != double.MinValue
                        && _fitnessDenominator > 0)
                    {
                        pt[idx] = f / _fitnessDenominator * FitnessWeight;
                    }
                }

                dataPoints.Add(pt);
            }

            List<int> clusters;
            if (shouldInitialize)
            {
                clusters = _kmeans.Cluster(dataPoints, true, KMeansMaxIterations);
                _clusteringInitialized = true;
            }
            else
            {
                clusters = _kmeans.Cluster(dataPoints, false, 0);
            }

            for (int i = 0; i < clusters.Count && i < individuals.Count; i++)
            {
                individuals[i].ClustGrp = clusters[i];
            }
        }

        /// <summary>
        /// Processes evaluated individuals and updates population.
        /// When ClusterEliteCount > 0 the N best individuals from each cluster
        /// are guaranteed to survive into the next generation, preventing
        /// cluster extinction.
        /// </summary>
        public List<GAIndividual> ProcessEvaluatedIndividuals(List<GAIndividual> evaluated)
        {
            ClusterPopulation(evaluated);
            _currentPopulation = evaluated;
            if (RetainEvaluatedHistory)
                _allEvaluatedIndividuals.AddRange(evaluated);

            int totalPop = evaluated.Count;
            int elitePerCluster = Math.Max(0, ClusterEliteCount);

            var clusterElites = new List<GAIndividual>();
            if (elitePerCluster > 0)
            {
                for (int c = 0; c < NumClusters; c++)
                {
                    var best = evaluated
                        .Where(i => i.ClustGrp == c)
                        .OrderBy(i => Maximize ? -i.Fitness : i.Fitness)
                        .Take(elitePerCluster)
                        .Select(i => i.Clone())
                        .ToList();
                    clusterElites.AddRange(best);
                }
            }

            int reservedSlots = clusterElites.Count;
            int slotsForEvolution = Math.Max(0, totalPop - reservedSlots);

            List<GAIndividual> evolvedPart = new List<GAIndividual>();

            for (int clustIdx = 0; clustIdx < NumClusters; clustIdx++)
            {
                List<GAIndividual> clusterIndividuals = evaluated
                    .Where(i => i.ClustGrp == clustIdx)
                    .ToList();

                if (clusterIndividuals.Count > 0)
                {
                    List<GAIndividual> newClusterGen = SolveOneGeneration(clusterIndividuals);
                    evolvedPart.AddRange(newClusterGen);
                }
            }

            List<GAIndividual> newGeneration = new List<GAIndividual>(clusterElites);

            var eliteIds = new HashSet<string>(clusterElites.Select(e => e.Id));
            var nonDuplicateEvolved = evolvedPart.Where(e => !eliteIds.Contains(e.Id)).ToList();
            newGeneration.AddRange(nonDuplicateEvolved);

            if (newGeneration.Count > totalPop)
                newGeneration = newGeneration.Take(totalPop).ToList();

            return newGeneration;
        }

        /// <summary>
        /// Exports best individuals from each cluster
        /// </summary>
        public List<GAIndividual> GetBestsFromClusters(int numBests)
        {
            List<GAIndividual> result = new List<GAIndividual>();

            for (int i = 0; i < NumClusters; i++)
            {
                List<GAIndividual> clusterBests = _currentPopulation
                    .Where(p => p.ClustGrp == i)
                    .OrderBy(p => p.Fitness)
                    .Take(numBests)
                    .ToList();

                result.AddRange(clusterBests);
            }

            return result;
        }

        private GAIndividual FindBest(List<GAIndividual> individuals)
        {

            return Maximize
                ? individuals.OrderByDescending(i => i.Fitness).First()
                : individuals.OrderBy(i => i.Fitness).First();
        }

        private GAIndividual FindWorst(List<GAIndividual> individuals)
        {
            return Maximize
                ? individuals.OrderBy(i => i.Fitness).First()
                : individuals.OrderByDescending(i => i.Fitness).First();
        }

        private List<GAIndividual> SelectElite(List<GAIndividual> individuals, int count)
        {
            return individuals
                .OrderBy(i => i.Fitness)
                .Take(count)
                .Select(i => i.Clone())
                .ToList();
        }

        private List<GAIndividual> SelectTournament(List<GAIndividual> individuals, int count)
        {
            List<GAIndividual> selected = new List<GAIndividual>();

            for (int i = 0; i < count - 1; i++)
            {
                int sampleSize = Math.Min(3, individuals.Count);
                List<GAIndividual> tournament = GAOperators.Sample(individuals, sampleSize, Rng);

                GAIndividual winner = FindBest(tournament);
                selected.Add(winner.Clone());
            }
            if (individuals.Count == 0)
            {
                RhinoApp.WriteLine("Individuals are null");
            }
            selected.Add(FindBest(individuals).Clone());
            return selected;
        }

        private List<GAIndividual> Crossover(List<GAIndividual> individuals, int numChildren)
        {
            List<GAIndividual> children = new List<GAIndividual>();

            for (int i = 0; i < numChildren; i++)
            {
                List<GAIndividual> parents = GAOperators.Sample(individuals, 2, Rng);
                if (parents.Count == 2)
                {
                    var (child1, child2) = GAOperators.Recombine(parents[0], parents[1], BlxAlpha, Rng);
                    children.Add(child1);
                    children.Add(child2);
                }
            }

            return children;
        }

        /// <summary>
        /// K-Means clustering with K-means++ initialization, multi-dimensional support,
        /// and iterative centroid updates.
        /// </summary>
        private class SimpleKMeans
        {
            private int _numClusters;
            private List<double[]> _centroids;
            private Random _random;

            public SimpleKMeans(int numClusters, Random random)
            {
                _numClusters = Math.Max(1, numClusters);
                _centroids = new List<double[]>();
                _random = random ?? new Random();
            }

            /// <summary>
            /// Clusters the data points. When initialize is true, centroids are
            /// seeded using K-means++. Runs up to maxIterations of assign-update.
            /// </summary>
            public List<int> Cluster(List<double[]> data, bool initialize, int maxIterations)
            {
                if (data.Count == 0)
                    return new List<int>();

                if (initialize || _centroids.Count != _numClusters)
                {
                    InitializeCentroidsPlusPlus(data);
                }

                List<int> assignments = AssignToClusters(data);

                for (int iter = 0; iter < maxIterations; iter++)
                {
                    UpdateCentroids(data, assignments);
                    List<int> newAssignments = AssignToClusters(data);

                    bool converged = true;
                    for (int i = 0; i < assignments.Count; i++)
                    {
                        if (assignments[i] != newAssignments[i])
                        {
                            converged = false;
                            break;
                        }
                    }

                    assignments = newAssignments;
                    if (converged) break;
                }

                return assignments;
            }

            /// <summary>
            /// K-means++ seeding: first centroid random, subsequent centroids
            /// chosen with probability proportional to squared distance.
            /// </summary>
            private void InitializeCentroidsPlusPlus(List<double[]> data)
            {
                _centroids.Clear();

                int firstIdx = _random.Next(data.Count);
                _centroids.Add((double[])data[firstIdx].Clone());

                for (int c = 1; c < _numClusters; c++)
                {
                    double[] distances = new double[data.Count];
                    double totalDist = 0;

                    for (int i = 0; i < data.Count; i++)
                    {
                        double minDist = double.MaxValue;
                        foreach (double[] centroid in _centroids)
                        {
                            double dist = SquaredDistance(data[i], centroid);
                            if (dist < minDist) minDist = dist;
                        }
                        distances[i] = minDist;
                        totalDist += minDist;
                    }

                    if (totalDist == 0)
                    {
                        _centroids.Add((double[])data[_random.Next(data.Count)].Clone());
                        continue;
                    }

                    double r = _random.NextDouble() * totalDist;
                    double cumulative = 0;
                    bool added = false;
                    for (int i = 0; i < data.Count; i++)
                    {
                        cumulative += distances[i];
                        if (cumulative >= r)
                        {
                            _centroids.Add((double[])data[i].Clone());
                            added = true;
                            break;
                        }
                    }

                    if (!added)
                        _centroids.Add((double[])data[data.Count - 1].Clone());
                }
            }

            private List<int> AssignToClusters(List<double[]> data)
            {
                List<int> assignments = new List<int>(data.Count);
                foreach (double[] point in data)
                {
                    int bestCluster = 0;
                    double bestDist = double.MaxValue;

                    for (int c = 0; c < _centroids.Count; c++)
                    {
                        double dist = SquaredDistance(point, _centroids[c]);
                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            bestCluster = c;
                        }
                    }

                    assignments.Add(bestCluster);
                }
                return assignments;
            }

            private void UpdateCentroids(List<double[]> data, List<int> assignments)
            {
                int dims = data[0].Length;

                for (int c = 0; c < _numClusters; c++)
                {
                    List<double[]> clusterPoints = new List<double[]>();
                    for (int i = 0; i < assignments.Count; i++)
                    {
                        if (assignments[i] == c)
                            clusterPoints.Add(data[i]);
                    }

                    if (clusterPoints.Count > 0)
                    {
                        double[] newCentroid = new double[dims];
                        for (int d = 0; d < dims; d++)
                        {
                            double sum = 0;
                            for (int p = 0; p < clusterPoints.Count; p++)
                                sum += clusterPoints[p][d];
                            newCentroid[d] = sum / clusterPoints.Count;
                        }
                        _centroids[c] = newCentroid;
                    }
                }
            }

            private double SquaredDistance(double[] p1, double[] p2)
            {
                double sum = 0;
                int dims = Math.Min(p1.Length, p2.Length);
                for (int d = 0; d < dims; d++)
                {
                    double diff = p1[d] - p2[d];
                    sum += diff * diff;
                }
                return sum;
            }
        }

        public void IncrementGeneration()
        {
            _currentGeneration++;
        }

        public int CurrentGeneration { get { return _currentGeneration; } }
        public GAIndividual BestOfAll { get { return _bestOfAll; } }
        public List<GAIndividual> AllEvaluatedIndividuals { get { return _allEvaluatedIndividuals; } }

        /// <summary>
        /// Ensures chromosome template lengths and rule markers are inferred from the population when not preset.
        /// </summary>
        private void EnsureTemplatesFromPopulation(List<GAIndividual> individuals)
        {
            if (individuals == null || individuals.Count == 0)
                return;
            if (_chromosomeTemplateLengths != null && _chromosomeTemplateLengths.Count > 0)
                return;

            (_chromosomeTemplateLengths, _ruleMarkersTemplate) = GAOperators.ParseSegments(individuals[0].Chromosome);
        }
    }
}
