// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Poisson regression with a log link and known unit dispersion.</summary>
public sealed class PoissonFit : CountFit
{
    internal PoissonFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal PoissonFit(FitSummary summary, CountState state) : base(summary, state) { }
}
