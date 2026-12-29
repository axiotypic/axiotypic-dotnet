// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A named response for successes out of a known number of trials.</summary>
/// <remarks>
/// Use <c>On</c> to choose predictors and any offset. The resulting <see cref="RegressionFormula"/>
/// reads the named columns when you call <see cref="RegressionFormula.Bind"/>. The model uses
/// the logit link.
/// </remarks>
public sealed class BinomialColumn
{
    private readonly string _successes;
    private readonly BinomialColumns? _columns;
    private readonly Func<IReadOnlyDataFrame, BinomialResponse> _read;

    internal BinomialColumn(string successes, Func<IReadOnlyDataFrame, BinomialResponse> read)
        => (_successes, _read) = (successes, read);

    internal BinomialColumn(CountColumn successes, CountColumn trials)
    {
        if (trials.Name == successes.Name)
        {
            throw new ArgumentException($"Duplicate input '{MessageText.Describe(trials.Name)}'.", nameof(trials));
        }

        _successes = successes.Name;
        _columns = new BinomialColumns(successes, trials);
        _read = _columns.Read;
    }

    /// <summary>Validates names, link and terms before any frame is read.</summary>
    /// <remarks>The model has an intercept only if the terms include <see cref="Formula.Intercept"/>. R and Patsy add one
    /// to <c>y ~ x</c>.</remarks>
    public RegressionFormula On(TermSet terms, Link link = Link.Logit, OffsetColumn? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (link != Link.Logit)
        {
            throw new ArgumentException("Use the logit link for binomial data.", nameof(link));
        }

        return new RegressionFormula(new FormulaPlan(terms.Terms, _successes, offset?.Name, _columns?.Trials.Name), _read, offset,
            link, _columns);
    }
}
