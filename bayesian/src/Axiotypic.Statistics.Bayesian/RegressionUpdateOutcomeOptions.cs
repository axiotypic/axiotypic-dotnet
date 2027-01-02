// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The optional inputs of a regression prediction in an update, for <see cref="UpdateModel.OutcomeWithOptions"/>.</summary>
/// <remarks>
/// They have the names and meanings of the optional arguments of
/// <see cref="UpdateModel.Outcome(string, RegressionSpec, DesignMatrix, CoefficientExpr, Offset?, ReadOnlySpan{int}, Expr?, Expr?)"/>.
/// The training specification decides which ones a prediction needs, as it does for <see cref="RegressionOutcomeOptions"/>.
/// <para>
/// A model takes <see cref="RegressionOutcomeOptions"/>, which also has group effects. An update cannot use those of the
/// original model, so there is no setting for them here. Add them with <see cref="AdditionalPredictor"/>, as
/// <see cref="UpdateModel.ObserveWithOptions"/> explains.
/// </para>
/// <para>
/// The update checks the values when you pass them, and not before. To change one value, copy the options with <c>with</c>.
/// Two copies are equal only if they hold the same expressions and the same list, and not merely equal values.
/// </para>
/// </remarks>
public sealed record RegressionUpdateOutcomeOptions
{
    private readonly int[] _trials = [];

    /// <summary>Gets the offsets of the new rows. Set them only if training used an offset, and then of the same kind.</summary>
    public Offset? Offset { get; init; }

    /// <summary>Gets the number of trials in each new row of binomial data, which can be zero.</summary>
    /// <remarks>
    /// The options copy the list that you set. To use a span, write <c>[.. span]</c>. The default is an empty list.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public IReadOnlyList<int> Trials
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Trials));
            _trials = [.. value];
            field = Array.AsReadOnly(_trials);
        }
    } = [];

    /// <summary>Gets the same counts as <see cref="Trials"/> without another copy of them.</summary>
    internal ReadOnlySpan<int> TrialCounts => _trials;

    /// <summary>Gets the standard deviation of Gaussian data, common to all rows or with one value per row.</summary>
    public Expr? StandardDeviation { get; init; }

    /// <summary>Gets deviations of your own to add to the linear predictor, common to all rows or with one value per row.</summary>
    public Expr? AdditionalPredictor { get; init; }
}
