// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

// Baseline for moving the four existing seed layouts to a common factory. Keep the words fixed at that migration.
public sealed class RegressionStreamTests
{
    [Fact]
    public void TheFirstBlockDependsOnTheOperationAsWellAsTheSeedAndChildIndex()
    {
        // ParametricBootstrapTest.cs
        Check(0x42535450, [0x22E95A4710D49153UL, 0x298E11B9BA338472UL, 0xA6BAF7BAC519BB22UL, 0x2214ED183FEFF862UL]);
        // PairsBootstrap.cs
        Check(0x50414952, [0xC150813F630B991BUL, 0x7A235ADFABA5EDDDUL, 0x915FC855C01143A7UL, 0x63BDD6806D51125BUL]);
        // RegressionPermutationTest.cs
        Check(0x5045524D, [0x846A111F6243A6CEUL, 0x347DEAFC25FEB6D2UL, 0x599E57D3254BA54CUL, 0x7E7A738721AA71F9UL]);
        // MixedBootstrap.cs
        Check(0x4D495842, [0x88211FB37C250534UL, 0x38C71647CB8481CFUL, 0x3700AB92148D7A85UL, 0x9AD66EA87E5FA35AUL]);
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
        // The low and high halves of the recorded words give [1, 4, 2] and [9, 6, 13].
        // The within-group residual sum of squares is 88/3 with four residual degrees of freedom.
        Assert.Equal(441d / 44, test.Statistics[7], 1e-11);
    }

    private static void Check(uint operation, ulong[] expected)
    {
        var stream = new Philox(((UInt128)operation << 96) | 4101UL, 7);
        Assert.Equal(expected, Enumerable.Range(0, 4).Select(_ => stream.NextUInt64()));
    }
}
