// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The optional inputs of a regression likelihood in an update, for <see cref="UpdateModel.ObserveWithOptions"/>.</summary>
/// <remarks>
/// They have the names and meanings of the optional arguments of
/// <see cref="UpdateModel.Observe(string, Modeling.RegressionSpec, CoefficientExpr, Expr?, Expr?)"/>. A Gaussian response
/// needs <see cref="StandardDeviation"/>, and the other responses refuse it.
/// <para>
/// A model takes <see cref="RegressionObservationOptions"/>, which also has group effects. An update cannot use those of the
/// original model, so there is no setting for them here. Add them with <see cref="AdditionalPredictor"/>, as
/// <see cref="UpdateModel.ObserveWithOptions"/> explains.
/// </para>
/// <para>
/// The update checks the values when you pass them, and not before. To change one value, copy the options with <c>with</c>.
/// </para>
/// </remarks>
public sealed record RegressionUpdateObservationOptions
{
    /// <summary>Gets the standard deviation of Gaussian observations, common to all rows or with one value per row.</summary>
    public Expr? StandardDeviation { get; init; }

    /// <summary>Gets deviations of your own to add to the linear predictor, common to all rows or with one value per row.</summary>
    public Expr? AdditionalPredictor { get; init; }
}
