using ShapeGrammar3D.Classes;

namespace ShapeGrammar3D.UnitTests;

/// <summary>
/// A seeded run must be repeatable: same settings + same seed ⇒ same populations.
/// The structural evaluation is replaced by a cheap synthetic fitness so the test
/// exercises only the GA (initial population, k-means, selection, crossover, mutation).
/// </summary>
[TestClass]
public class GAReproducibilityTests
{
    private static readonly List<int> Lengths = new() { 6, 4, 8 };
    private static readonly List<int> Markers = new() { UT.RULE010_MARKER, UT.RULE020_MARKER, UT.RULE041_MARKER };

    private static void Evaluate(List<GAIndividual> pop)
    {
        foreach (var ind in pop)
        {
            double active = ind.Chromosome.Count(g => g == 1);
            double paramSum = ind.ChromosomeParam.Where(p => p >= 0 && p <= 1).Sum();
            ind.Fitness = Math.Abs(paramSum - 5.0) + 0.1 * active;
            ind.TopoValues = new List<double> { active };
            ind.ShpeValues = new List<double> { paramSum };
            ind.ObjectiveValues = new List<double> { ind.Fitness, Math.Abs(active - 8) };
        }
    }

    private static string Fingerprint(IEnumerable<GAIndividual> pop) =>
        string.Join("|", pop.Select(i =>
            string.Join(",", i.Chromosome) + ";" +
            string.Join(",", i.ChromosomeParam.Select(p => p.ToString("R"))) + ";" +
            i.ClustGrp));

    private static List<string> RunSingleObjective(Random rng, int generations = 5)
    {
        var ga = new SG_GA { NumClusters = 3, PopulationSize = 30, Rng = rng };
        var pop = ga.CreateInitialGeneration(30, Lengths, Markers);
        var history = new List<string>();
        for (int g = 0; g < generations; g++)
        {
            Evaluate(pop);
            pop = ga.ProcessEvaluatedIndividuals(pop);
            history.Add(Fingerprint(pop));
        }
        return history;
    }

    private static List<string> RunMultiObjective(Random rng, int generations = 5)
    {
        var moga = new SG_MOGA { PopulationSize = 30, NumObjectives = 2, Rng = rng };
        var clusterer = new SG_GA { NumClusters = 3, Rng = rng };
        var pop = moga.CreateInitialGeneration(30, Lengths, Markers);
        var history = new List<string>();
        for (int g = 0; g < generations; g++)
        {
            Evaluate(pop);
            clusterer.ClusterPopulation(pop);
            pop = moga.ProcessEvaluatedIndividuals(pop);
            history.Add(Fingerprint(pop));
        }
        return history;
    }

    [TestMethod]
    public void SingleObjective_SameSeed_SameRun()
    {
        CollectionAssert.AreEqual(RunSingleObjective(new Random(7)), RunSingleObjective(new Random(7)));
    }

    [TestMethod]
    public void SingleObjective_DifferentSeed_DifferentRun()
    {
        CollectionAssert.AreNotEqual(RunSingleObjective(new Random(7)), RunSingleObjective(new Random(8)));
    }

    [TestMethod]
    public void MultiObjective_SameSeed_SameRun()
    {
        CollectionAssert.AreEqual(RunMultiObjective(new Random(11)), RunMultiObjective(new Random(11)));
    }

    [TestMethod]
    public void Settings_CreateRandom_IsSeededOnlyWhenFixedSeed()
    {
        var fixedA = new GrammarInterpreterSettings { FixedSeed = true, Seed = 123 }.CreateRandom();
        var fixedB = new GrammarInterpreterSettings { FixedSeed = true, Seed = 123 }.CreateRandom();
        Assert.AreEqual(fixedA.Next(), fixedB.Next());

        var free = new GrammarInterpreterSettings { FixedSeed = false, Seed = 123 }.CreateRandom();
        var seeded = new Random(123);
        // An unseeded generator matching 5 draws of Random(123) is practically impossible.
        bool allEqual = Enumerable.Range(0, 5).All(_ => free.Next() == seeded.Next());
        Assert.IsFalse(allEqual);
    }

    [TestMethod]
    public void Settings_Clone_CopiesSeedAndLists()
    {
        var s = new GrammarInterpreterSettings { FixedSeed = true, Seed = 99, TopologyMetrics = new List<int> { 1, 2 } };
        var c = s.Clone();
        Assert.AreEqual(99, c.Seed);
        Assert.IsTrue(c.FixedSeed);
        c.TopologyMetrics.Add(3);
        Assert.AreEqual(2, s.TopologyMetrics.Count, "Clone must not share the metric list.");
    }

    [TestMethod]
    public void InitialPopulation_HasMarkersAndSegmentLengths()
    {
        var pop = GAOperators.CreateStratifiedPopulation(10, Lengths, Markers, new Random(1));
        Assert.AreEqual(10, pop.Count);
        foreach (var ind in pop)
        {
            var (lengths, markers) = GAOperators.ParseSegments(ind.Chromosome);
            CollectionAssert.AreEqual(Lengths, lengths);
            CollectionAssert.AreEqual(Markers, markers);
            Assert.AreEqual(ind.Chromosome.Count, ind.ChromosomeParam.Count);
        }
    }
}
