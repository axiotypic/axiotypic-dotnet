// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling.Formulas;

/// <summary>A series specifying event counts.</summary>
/// <remarks>
/// The model uses the log link. <c>On</c> copies the observations and builds a specification.
/// Passing one series directly as the predictor omits the intercept. For a line with an intercept
/// use <c>Intercept + Effect(x)</c> in C# or <c>Intercept + Effect x</c> in F#.
/// </remarks>
public sealed class PoissonSeries
{
    private readonly Func<PoissonResponse> _read;

    internal PoissonSeries(Func<PoissonResponse> read) => _read = read;

    /// <summary>Snapshots the counts, design and optional log offsets.</summary>
    /// <inheritdoc cref="GaussianSeries.On(SeriesTerms, Link, Offset?)" path="/remarks|/exception"/>
    public RegressionSpec On(SeriesTerms terms, Link link = Link.Log, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return FormulaPlan.Bind(terms, _read(), link, offset);
    }

    /// <summary>Binds a single predictor without an intercept.</summary>
    /// <inheritdoc cref="GaussianSeries.On{T}(IReadOnlySeries{T})" path="/remarks|/exception"/>
    public RegressionSpec On<T>(IReadOnlySeries<T> series) where T : notnull, IEquatable<T> =>
        On(SeriesFormula.Effect(series));
}
