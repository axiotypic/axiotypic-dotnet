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
/// <example>
/// In this F# example 12 calls in 4 hours give an estimated rate of 3 per hour. Predict the expected number of
/// calls over a new half hour. For an intercept-only design, <c>Transform(1)</c> creates one row.
/// <code language="fsharp">
/// open System
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let calls = Series.Create([| 2; 7; 3 |], name = "calls")
/// let hours = Series.Create([| 1.; 2.; 1. |], name = "hours")
/// let spec = Poisson(calls).On(Intercept, offset = Offset.LogExposure hours)
/// let fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
/// let rate = exp fit.Coefficients[0] // 3 per hour
/// let exposure = Offset.LogExposure(ReadOnlySpan [| 0.5 |])
/// let expected = fit.PredictMean(fit.Schema.Transform(1), exposure)[0] // 1.5
/// </code>
/// </example>
public sealed class PoissonFit : CountFit
{
    internal PoissonFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) { }

    internal PoissonFit(FitSummary summary, CountState state) : base(summary, state) { }
}
