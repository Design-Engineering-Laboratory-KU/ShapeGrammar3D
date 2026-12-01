using ShapeGrammar3D.Classes;

namespace ShapeGrammar3D.UnitTests;

/// <summary>Gene-segment layout: [marker, genes..., END, marker, genes..., END, ...].</summary>
[TestClass]
public class GenotypeTests
{
    private static readonly int End = UT.RULE_END_MARKER;

    private static SG_Genotype TwoRuleGenotype() => new(
        new List<int> { UT.RULE010_MARKER, 1, 0, 1, End, UT.RULE020_MARKER, 0, 1, End },
        new List<double> { UT.RULE010_MARKER, 0.1, 0.2, 0.3, End, UT.RULE020_MARKER, 0.7, 0.8, End });

    [TestMethod]
    public void FindRange_ReturnsGenesBetweenMarkerAndEnd()
    {
        var gt = TwoRuleGenotype();

        int sid = -999, eid = -999;
        gt.FindRange(ref sid, ref eid, UT.RULE010_MARKER);
        Assert.AreEqual(1, sid);
        Assert.AreEqual(4, eid);

        sid = -999; eid = -999;
        gt.FindRange(ref sid, ref eid, UT.RULE020_MARKER);
        Assert.AreEqual(6, sid);
        Assert.AreEqual(8, eid);
    }

    [TestMethod]
    public void FindRange_MissingMarker_LeavesSentinels()
    {
        var gt = TwoRuleGenotype();
        int sid = -999, eid = -999;
        gt.FindRange(ref sid, ref eid, UT.RULE041_MARKER);
        Assert.AreEqual(-999, sid);
        Assert.AreEqual(-999, eid);
    }

    [TestMethod]
    public void TryGetGeneSegment_ReturnsIntAndDoubleGenes()
    {
        var gt = TwoRuleGenotype();

        Assert.IsTrue(gt.TryGetGeneSegment(UT.RULE020_MARKER, out var ints, out var doubles));
        CollectionAssert.AreEqual(new List<int> { 0, 1 }, ints);
        CollectionAssert.AreEqual(new List<double> { 0.7, 0.8 }, doubles);

        Assert.IsFalse(gt.TryGetGeneSegment(UT.RULE041_MARKER, out _, out _));
    }

    [TestMethod]
    public void ParseSegments_RecoversLengthsAndMarkers()
    {
        var (lengths, markers) = GAOperators.ParseSegments(TwoRuleGenotype().IntGenes);
        CollectionAssert.AreEqual(new List<int> { 3, 2 }, lengths);
        CollectionAssert.AreEqual(new List<int> { UT.RULE010_MARKER, UT.RULE020_MARKER }, markers);
    }

    [TestMethod]
    public void AlignChromosomeParams_KeepsMarkersAndClampsGenes()
    {
        var gt = TwoRuleGenotype();
        var ind = new GAIndividual(gt.IntGenes, gt.DGenes, "t");
        var aligned = GAOperators.AlignChromosomeParams(ind, new List<double> { 5, 1.7, -0.2, 0.4 });

        Assert.AreEqual(ind.Chromosome.Count, aligned.Count);
        Assert.AreEqual(UT.RULE010_MARKER, aligned[0]);   // marker copied from the chromosome
        Assert.AreEqual(1.0, aligned[1]);                 // clamped
        Assert.AreEqual(0.0, aligned[2]);                 // clamped
        Assert.AreEqual(0.4, aligned[3]);
        Assert.AreEqual(End, aligned[4]);
        Assert.AreEqual(0.5, aligned[6]);                 // missing candidate → 0.5
    }

    [TestMethod]
    public void Crossover_KeepsSegmentStructure()
    {
        var rng = new Random(3);
        var lengths = new List<int> { 5, 7 };
        var markers = new List<int> { UT.RULE010_MARKER, UT.RULE020_MARKER };
        var pop = GAOperators.CreateStratifiedPopulation(2, lengths, markers, rng);

        for (int k = 0; k < 50; k++)
        {
            var (c1, c2) = GAOperators.Recombine(pop[0], pop[1], 0.3, rng);
            foreach (var child in new[] { c1, c2 })
            {
                var (l, m) = GAOperators.ParseSegments(child.Chromosome);
                CollectionAssert.AreEqual(lengths, l);
                CollectionAssert.AreEqual(markers, m);
                Assert.AreEqual(child.Chromosome.Count, child.ChromosomeParam.Count);
                for (int i = 0; i < child.Chromosome.Count; i++)
                {
                    if (child.Chromosome[i] < 0)
                        Assert.AreEqual((double)child.Chromosome[i], child.ChromosomeParam[i]);
                    else
                        Assert.IsTrue(child.ChromosomeParam[i] >= 0 && child.ChromosomeParam[i] <= 1);
                }
            }
        }
    }

    [TestMethod]
    public void ChromosomeText_RoundTrips()
    {
        var gt = TwoRuleGenotype();
        var ind = new GAIndividual(gt.IntGenes, gt.DGenes, "42") { ClustGrp = 3 };
        var back = GAIndividual.ParseFromText(ind.ExportChromosomeText());

        Assert.IsNotNull(back);
        Assert.AreEqual("42", back.Id);
        CollectionAssert.AreEqual(ind.Chromosome, back.Chromosome);
        for (int i = 0; i < ind.ChromosomeParam.Count; i++)
            Assert.AreEqual(ind.ChromosomeParam[i], back.ChromosomeParam[i], 1e-3);
    }
}
