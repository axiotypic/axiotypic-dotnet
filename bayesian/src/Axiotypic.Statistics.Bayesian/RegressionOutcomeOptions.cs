// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The optional inputs of a regression prediction, for <see cref="Model.OutcomeWithOptions"/>.</summary>
/// <remarks>
/// They have the names and meanings of the optional arguments of
/// <see cref="Model.Outcome(string, RegressionSpec, DesignMatrix, CoefficientExpr, Offset?, ReadOnlySpan{int}, Expr?, Expr?, IReadOnlyList{GroupEffect}?)"/>.
/// The training specification decides which ones a prediction needs:
/// <list type="table">
/// <listheader><term>Setting</term><description>When to set it</description></listheader>
/// <item><term><see cref="Offset"/></term><description>Only if training used an offset, and then of the same kind.</description></item>
/// <item><term><see cref="Trials"/></term><description>Only for a binomial response.</description></item>
/// <item><term><see cref="StandardDeviation"/></term><description>Only for a Gaussian response.</description></item>
/// <item><term><see cref="Varying"/></term><description>Only if the specification has varying blocks.</description></item>
/// <item><term><see cref="AdditionalPredictor"/></term><description>Your choice, for any response.</description></item>
/// </list>
/// <para>
/// The model checks the values when you pass them, and not before. To change one value, copy the options with <c>with</c>.
/// Two copies are equal only if they hold the same expressions and the same lists, and not merely equal values.
/// </para>
/// </remarks>
public sealed record RegressionOutcomeOptions
{
    private readonly int[] _trials = [];

    /// <summary>Gets the offsets of the new rows.</summary>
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

    /// <summary>Gets one fitted group effect for each varying block of the specification, in the same order.</summary>
    /// <remarks>
    /// Map each effect to the new rows with <see cref="GroupEffect.ForRows"/>. The options copy the list that you set. A
    /// <see cref="GroupEffect"/> cannot change, so the copy holds the same effects. The default is an empty list.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public IReadOnlyList<GroupEffect> Varying
    {
        get;
        init => field = RegressionObservationOptions.Copy(value, nameof(Varying));
    } = [];
}
