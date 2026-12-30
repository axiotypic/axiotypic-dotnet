// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A named response for a real-valued outcome.</summary>
/// <remarks>
/// Use <c>On</c> to choose predictors and any offset. The resulting <see cref="RegressionFormula"/>
/// reads the named columns when you call <see cref="RegressionFormula.Bind"/>. The model uses
/// the identity link.
/// </remarks>
public sealed class GaussianColumn
{
    private readonly Func<IReadOnlyDataFrame, GaussianResponse> _read;

    private readonly string _name;

    internal GaussianColumn(string name, Func<IReadOnlyDataFrame, GaussianResponse> read) => (_name, _read) = (name, read);

    /// <summary>Validates the term hierarchy and returns a reusable, unbound formula.</summary>
    /// <remarks>The model has an intercept only if the terms include <see cref="Formula.Intercept"/>. R and Patsy add one
    /// to <c>y ~ x</c>.</remarks>
    public RegressionFormula On(TermSet terms, Link link = Link.Identity, OffsetColumn? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (link != Link.Identity)
        {
            throw new ArgumentException("A Gaussian response requires the identity link.", nameof(link));
        }

        return new RegressionFormula(new FormulaPlan(terms.Terms, _name, offset?.Name), _read, offset);
    }
}
