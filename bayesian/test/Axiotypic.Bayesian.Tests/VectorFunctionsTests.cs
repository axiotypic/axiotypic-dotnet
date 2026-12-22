// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class VectorFunctionsTests
{
    [Fact]
    public void LogOnePlusGivesTheSameValuesInPlaceAcrossChunks()
    {
        var random = new Philox(6);
        var x = new double[600];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = Math.Pow(2, random.NextInt32(-60, 1)) * ((2 * random.NextDouble()) - 0.9);
        }

        x[0] = -1;
        x[1] = 0;
        var separate = new double[x.Length];
        VectorFunctions.LogOnePlus(x, separate);
        var inPlace = (double[])x.Clone();
        VectorFunctions.LogOnePlus(inPlace, inPlace);

        Assert.Equal(separate, inPlace);
        Assert.True(double.IsNaN(CompiledModel.LogOnePlus(-1)) && double.IsNaN(separate[0]));
        Assert.Equal(0, separate[1]);
        for (var i = 2; i < x.Length; i++)
        {
            Assert.Equal(CompiledModel.LogOnePlus(x[i]), separate[i], Math.Abs(separate[i]) * 1e-15);
        }
    }

    [Fact]
    public void SumOfExponentialsIsZeroForNoValuesAndExactAtTheShift()
    {
        Assert.Equal(0, VectorFunctions.SumOfExponentials(3, []));
        Assert.Equal(600, VectorFunctions.SumOfExponentials(-2, Enumerable.Repeat(-2.0, 600).ToArray()));
    }
}
