// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

/// <summary>An immutable recipe for binding a fresh design and response on each training frame.</summary>
/// <remarks>
/// Bind once per training set. For cross-validation, learn a separate schema on the training
/// rows of each fold, then transform that fold's held-out rows with the schema. This keeps
/// information from the held-out rows out of the training transformations.
/// </remarks>
public sealed class RegressionFormula
{
    private readonly FormulaPlan _plan;
    private readonly Func<IReadOnlyDataFrame, Response> _response;
    private readonly Link _link;
    private readonly OffsetColumn? _offset;
    private readonly BinomialColumns? _counts;

    internal RegressionFormula(FormulaPlan plan, Func<IReadOnlyDataFrame, Response> response, OffsetColumn? offset,
        Link link = Link.Identity, BinomialColumns? counts = null)
        => (_plan, _response, _offset, _link, _counts) = (plan, response, offset, link, counts);

    /// <summary>Reads the named columns and learns transforms from this frame alone.</summary>
    /// <param name="frame">Training data with one column of the specified type for each required name.</param>
    /// <returns>A new specification containing the encoded observations and their schema.</returns>
    /// <exception cref="ArgumentException">A required column is missing, ambiguous or incompatible,
    /// or the supplied data cannot be encoded as specified.</exception>
    public RegressionSpec Bind(IReadOnlyDataFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return _plan.Bind(frame, _response(frame), _link, _offset?.Read(frame));
    }

    /// <summary>Describes this formula as data, which an <see cref="AnalysisPlan"/> can check and save.</summary>
    /// <exception cref="NotSupportedException">The formula has a part that a plan cannot hold.</exception>
    /// <exception cref="ArgumentException">A category has no levels of its own, or its levels do not suit its coding.</exception>
    internal PlanFormula Describe() =>
        _counts is null ? throw new NotSupportedException(
            "A plan needs a binomial formula with a column of successes and a column of trials.")
        : _offset is not null ? throw new NotSupportedException("A plan cannot hold a formula with an offset.")
        : _plan.Describe(_counts);
}
