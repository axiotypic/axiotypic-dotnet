// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A named response for event counts.</summary>
/// <remarks>
/// Use <c>On</c> to choose predictors and any offset. The resulting <see cref="RegressionFormula"/>
/// reads the named columns when you call <see cref="RegressionFormula.Bind"/>. The model uses
/// the log link.
/// </remarks>
public sealed class PoissonColumn
{
    private readonly Func<IReadOnlyDataFrame, PoissonResponse> _read;

    private readonly string _name;

    internal PoissonColumn(string name, Func<IReadOnlyDataFrame, PoissonResponse> read) => (_name, _read) = (name, read);

    /// <summary>Validates the term hierarchy and returns a reusable, unbound formula.</summary>
    /// <remarks>The model has an intercept only if the terms include <see cref="Formula.Intercept"/>. R and Patsy add one
    /// to <c>y ~ x</c>.</remarks>
    public RegressionFormula On(TermSet terms, Link link = Link.Log, OffsetColumn? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (link != Link.Log)
        {
            throw new ArgumentException("A Poisson response requires the log link.", nameof(link));
        }

        return new RegressionFormula(new FormulaPlan(terms.Terms, _name, offset?.Name), _read, offset, link);
    }
}
