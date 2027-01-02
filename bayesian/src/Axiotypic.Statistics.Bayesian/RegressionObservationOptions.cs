// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The optional inputs of a regression likelihood, for <see cref="Model.ObserveWithOptions"/>.</summary>
/// <remarks>
/// They have the names and meanings of the optional arguments of
/// <see cref="Model.Observe(string, Modeling.RegressionSpec, CoefficientExpr, Expr?, Expr?, IReadOnlyList{GroupEffect}?)"/>.
/// A Gaussian response needs <see cref="StandardDeviation"/>, and the other responses refuse it. A specification with varying
/// blocks needs <see cref="Varying"/>. The offset and the numbers of trials are not here, because the specification has those
/// of the training rows.
/// <para>
/// The model checks the values when you pass them, and not before. To change one value, copy the options with <c>with</c>.
/// Two copies are equal only if they hold the same expressions and the same list, and not merely equal values.
/// </para>
/// </remarks>
public sealed record RegressionObservationOptions
{
    /// <summary>Gets the standard deviation of Gaussian observations, common to all rows or with one value per row.</summary>
    public Expr? StandardDeviation { get; init; }

    /// <summary>Gets deviations of your own to add to the linear predictor, common to all rows or with one value per row.</summary>
    public Expr? AdditionalPredictor { get; init; }

    /// <summary>Gets one group effect for each varying block of the specification, in the same order.</summary>
    /// <remarks>
    /// The options copy the list that you set. A <see cref="GroupEffect"/> cannot change, so the copy holds the same effects.
    /// The default is an empty list.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public IReadOnlyList<GroupEffect> Varying { get; init => field = Copy(value, nameof(Varying)); } = [];

    internal static IReadOnlyList<T> Copy<T>(IReadOnlyList<T> values, string parameter)
    {
        ArgumentNullException.ThrowIfNull(values, parameter);
        return Array.AsReadOnly([.. values]);
    }
}
