// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Baseline for moving the four existing seed layouts to a common factory. Keep the words fixed at that migration.
public sealed class RegressionStreamTests
{
    [Fact]
    public void TheFirstBlockDependsOnTheOperationAsWellAsTheSeedAndChildIndex()
    {
        Check(RandomStreamOperation.RegressionParametricBootstrap, 0x42535450,
            [0x22E95A4710D49153UL, 0x298E11B9BA338472UL, 0xA6BAF7BAC519BB22UL, 0x2214ED183FEFF862UL]);
        Check(RandomStreamOperation.RegressionPairsBootstrap, 0x50414952,
            [0xC150813F630B991BUL, 0x7A235ADFABA5EDDDUL, 0x915FC855C01143A7UL, 0x63BDD6806D51125BUL]);
        Check(RandomStreamOperation.RegressionPermutation, 0x5045524D,
            [0x846A111F6243A6CEUL, 0x347DEAFC25FEB6D2UL, 0x599E57D3254BA54CUL, 0x7E7A738721AA71F9UL]);
        // These words come from NumPy, which also gives the words above:
        // Philox(SeedSequence((0x424C4F4B << 96) | 4101, spawn_key=(7,))).random_raw(4).
        Check(RandomStreamOperation.RegressionBlockBootstrap, 0x424C4F4B,
            [0xAB29B52AB1868DE3UL, 0xC396D93914F79FDAUL, 0xDAF55CCFF6F24F0FUL, 0x429EBEBA231B9F4FUL]);
        Check(RandomStreamOperation.RegressionMixedBootstrap, 0x4D495842,
            [0x88211FB37C250534UL, 0x38C71647CB8481CFUL, 0x3700AB92148D7A85UL, 0x9AD66EA87E5FA35AUL]);
    }

    [Fact]
    public void AMonteCarloPermutationConsumesTheIndexedStream()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("group", [0d, 0, 0, 1, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2, 4, 6, 9, 13]), Link.Identity);
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term("group"))).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(reduced, spec, 8, 4101,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(test.IsExact);
        Assert.Equal(new PhiloxStreamRange(4101, RandomStreamOperation.RegressionPermutation, 8), test.Streams);
        var exact = RegressionPermutationTest.Compare(reduced, spec, 800, 4101,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(exact.Streams);
        Assert.Equal(800, exact.RequestedPermutations);
        Assert.Equal(720, exact.Permutations);
        // The low and high halves of the recorded words give [1, 4, 2] and [9, 6, 13].
        // The within-group residual sum of squares is 88/3 with four residual degrees of freedom.
        Assert.Equal(441d / 44, test.Statistics[7], 1e-11);
    }

    [Fact]
    public void SharedChildrenRequireTheSameKeyAndOverlappingIndices()
    {
        var two = new PhiloxStreamRange(4101, RandomStreamOperation.BayesianFit, 2);
        Assert.Equal(two, two.Intersect(new(4101, RandomStreamOperation.BayesianFit, 4)));
        Assert.Null(two.Intersect(new(4102, two.Operation, 2)));
        Assert.Null(two.Intersect(new(4101, two.Operation, 2, run: 1)));
        Assert.Null(two.Intersect(new(4101, RandomStreamOperation.BayesianMove, 2)));
        Assert.Null(two.Intersect(new(4101, two.Operation, 2, first: 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhiloxStreamRange(4101, two.Operation, 2, first: uint.MaxValue));
    }

    private static void Check(RandomStreamOperation operation, uint word, ulong[] expected)
    {
        var stream = PhiloxStreams.Create(4101, operation, job: 7);
        Assert.Equal(expected, Enumerable.Range(0, 4).Select(_ => stream.NextUInt64()));
        foreach (var seed in new[] { 0UL, 9203UL, ulong.MaxValue })
        {
            foreach (var child in new[] { 0U, 17U, uint.MaxValue })
            {
                var old = new Philox(((UInt128)word << 96) | seed, child);
                var current = PhiloxStreams.Create(seed, operation, job: child);
                for (var i = 0; i < 12; i++)
                {
                    Assert.Equal(old.NextUInt64(), current.NextUInt64());
                }
            }
        }
    }
}
