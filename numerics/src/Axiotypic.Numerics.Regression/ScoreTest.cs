// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Numerics.Regression;

/// <summary>Rao's efficient score test of additional terms with an asymptotic chi-squared reference.</summary>
public readonly record struct ScoreTest(double Statistic, int DegreesOfFreedom, double PValue)
{
    /// <summary>Tests the omitted columns at the reduced maximum without fitting the larger model.</summary>
    public static ScoreTest Compare(RegressionFit reduced, RegressionSpec full)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (reduced is not CountFit fit || full.Missing.Count != 0)
        {
            throw new ArgumentException("Use a complete binomial or Poisson specification and its reduced fit.");
        }

        var score = new CountScore(fit, full);
        var statistic = score.Evaluate();
        var df = score.DegreesOfFreedom;
        return new(statistic, df, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }
}
