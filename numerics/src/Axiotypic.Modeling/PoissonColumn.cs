// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>A response column awaiting its predictors.</summary>
public sealed class PoissonColumn
{
    private readonly Func<IReadOnlyDataFrame, PoissonResponse> _read;

    private readonly string _name;

    internal PoissonColumn(string name, Func<IReadOnlyDataFrame, PoissonResponse> read) => (_name, _read) = (name, read);

    /// <summary>Validates the term hierarchy and returns a reusable, unbound formula.</summary>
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
