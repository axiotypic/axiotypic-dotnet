// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Logistic regression with known unit dispersion.</summary>
public sealed class BinomialFit : CountFit
{
    internal BinomialFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal BinomialFit(FitSummary summary, CountState state) : base(summary, state) { }
}
