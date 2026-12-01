using System.Diagnostics;
using ShapeGrammar3D.Classes;

namespace ShapeGrammar3D.UnitTests;

/// <summary>
/// StructuralEvaluator.EvaluatePopulation on a grid frame with a subdivision rule:
///  - parallel and sequential evaluation must give identical individuals;
///  - the Benchmark test prints timings. It is skipped in a normal run; start it with
///    dotnet test --filter TestCategory=Benchmark
///    (SG_BENCH_NX / SG_BENCH_POP / SG_BENCH_CSOPT set the size).
/// </summary>
[TestClass]
public class EvaluationTests
{
    public TestContext TestContext { get; set; } = null!;

    private static (List<GAIndividual> pop, StructuralEvaluator.EvaluationOutcome outcome, TimeSpan time) Evaluate(
        int nx, int popSize, int csOpt, bool parallel)
    {
        var shape = TestModels.GridFrame(nx, nx);
        var rules = TestModels.SubdivisionRules();
        var settings = new GrammarInterpreterSettings
        {
            PopulationSize = popSize, CroSecOpt = csOpt, CSOptIterations = 10, Parallel = parallel
        }.Sanitize();
        var feas = LargeRunEngine.FeasibilityFrom(settings);

        var lengths = StructuralEvaluator.GetChromosomeLengths(rules, shape);
        var markers = rules.Select(r => r.RuleMarker).ToList();
        var population = GAOperators.CreateStratifiedPopulation(popSize, lengths, markers, new Random(1));

        var sw = Stopwatch.StartNew();
        var outcome = StructuralEvaluator.EvaluatePopulation(population, shape, rules, settings, feas, false, false);
        sw.Stop();
        return (population, outcome, sw.Elapsed);
    }

    private static string Describe(GAIndividual i) =>
        $"{i.Fitness:R}|{string.Join(",", i.ObjectiveValues.Select(v => v.ToString("R")))}|" +
        $"{string.Join(",", i.TopoValues.Select(v => v.ToString("R")))}|{string.Join(",", i.ShpeValues.Select(v => v.ToString("R")))}|{i.Feas:R}";

    [TestMethod]
    public void ParallelAndSequential_GiveIdenticalResults()
    {
        var seq = Evaluate(3, 12, 1, parallel: false);
        var par = Evaluate(3, 12, 1, parallel: true);

        CollectionAssert.AreEqual(seq.pop.Select(Describe).ToList(), par.pop.Select(Describe).ToList());
        CollectionAssert.AreEqual(seq.outcome.Warnings, par.outcome.Warnings);
        CollectionAssert.AreEqual(seq.outcome.Remarks, par.outcome.Remarks);
        Assert.IsTrue(seq.pop.All(i => i.Fitness > 0 && i.Fitness < double.MaxValue), "every individual should solve");
        // the subdivision rule must actually produce different structures
        Assert.IsTrue(seq.pop.Select(i => i.TopoValues[0]).Distinct().Count() > 1, "rule should vary the topology");
    }

    [TestMethod, TestCategory("Benchmark")]
    public void Benchmark_EvaluatePopulation_GridFrame()
    {
        if (Environment.GetEnvironmentVariable("SG_BENCH") != "1")
            Assert.Inconclusive("Benchmark: set SG_BENCH=1 to run.");

        int nx = int.Parse(Environment.GetEnvironmentVariable("SG_BENCH_NX") ?? "6");
        int pop = int.Parse(Environment.GetEnvironmentVariable("SG_BENCH_POP") ?? "48");
        int csOpt = int.Parse(Environment.GetEnvironmentVariable("SG_BENCH_CSOPT") ?? "0");

        Evaluate(2, 4, 0, parallel: false); // warm-up (JIT, Rhino)
        var seq = Evaluate(nx, pop, csOpt, parallel: false);
        var par = Evaluate(nx, pop, csOpt, parallel: true);

        CollectionAssert.AreEqual(seq.pop.Select(Describe).ToList(), par.pop.Select(Describe).ToList());

        string line = $"BENCH nx={nx} pop={pop} csopt={csOpt}: sequential {seq.time.TotalSeconds:F2} s, " +
                      $"parallel {par.time.TotalSeconds:F2} s ({Environment.ProcessorCount} threads), " +
                      $"mean fitness {seq.pop.Average(i => i.Fitness):G10}";
        TestContext.WriteLine(line);
        File.AppendAllText(Path.Combine(Path.GetTempPath(), "sg3d_bench.txt"), line + Environment.NewLine);
    }
}
