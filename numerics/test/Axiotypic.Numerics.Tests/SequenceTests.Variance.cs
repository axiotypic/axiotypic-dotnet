// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SequenceTestsVariance
{
    [Fact]
    public void Variance_Enumerable_MatchesSpanVariance()
    {
        double[] values = [2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0];

        var expectedVariance = Sequence.Variance(values);
        var actualVariance = Sequence.Variance(YieldValues(values));

        Assert.Equal(expectedVariance, actualVariance, 1e-12);
    }

    [Fact]
    public void PopulationVariance_Enumerable_MatchesSpanPopulationVariance()
    {
        double[] values = [2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0];

        var expectedVariance = Sequence.PopulationVariance(values);
        var actualVariance = Sequence.PopulationVariance(YieldValues(values));

        Assert.Equal(expectedVariance, actualVariance, 1e-12);
    }

    private static IEnumerable<double> YieldValues(double[] values)
    {
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
