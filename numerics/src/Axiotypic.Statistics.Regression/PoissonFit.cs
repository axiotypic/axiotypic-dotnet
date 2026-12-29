// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Poisson regression with a log link and known unit dispersion.</summary>
/// <remarks>
/// The expected count and variance are equal at a given set of predictors. The linear predictor is the
/// natural logarithm of the expected count. With a log exposure offset, the remaining terms model the
/// log rate per unit of exposure. The fitted values still include the exposure and give expected counts.
/// </remarks>
public sealed class PoissonFit : CountFit
{
    internal PoissonFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal PoissonFit(FitSummary summary, CountState state) : base(summary, state) { }
}
