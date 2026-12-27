// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling.Formulas;

/// <summary>A Gaussian response series. The values are copied at On.</summary>
public sealed class GaussianSeries
{
    private readonly Func<GaussianResponse> _read;

    internal GaussianSeries(Func<GaussianResponse> read) => _read = read;

    /// <summary>Snapshots responses and predictors, including the training transformations.</summary>
    /// <remarks>
    /// Without <see cref="SeriesFormula.Intercept"/>, each category needs a chosen <see cref="Coding"/>, unless one
    /// category uses <see cref="Coding.Indicators"/> to estimate every level. Treatment coding then fixes the
    /// reference level at zero, and sum coding makes the level effects add to zero.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The terms are not valid together, or there is no intercept and a category has no chosen coding.
    /// </exception>
    public RegressionSpec On(SeriesTerms terms, Link link = Link.Identity, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return new FormulaPlan(terms.Terms).Bind(null, _read(), link, offset);
    }

    /// <summary>Binds a single predictor without an intercept.</summary>
    /// <remarks>
    /// Use this for a numeric series. A categorical series is an error here, because it has no intercept and no chosen
    /// coding. Add <see cref="SeriesFormula.Intercept"/>, or choose a coding with
    /// <see cref="SeriesFormula.Categorical{T}"/>. To add an offset, wrap the series in
    /// <see cref="SeriesFormula.Effect{T}"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The series is categorical, or it is not numeric.</exception>
    public RegressionSpec On<T>(IReadOnlySeries<T> series) where T : notnull, IEquatable<T> =>
        On(SeriesFormula.Effect(series));
}
