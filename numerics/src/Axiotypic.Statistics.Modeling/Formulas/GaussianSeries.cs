// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling.Formulas;

/// <summary>A series specifying a real-valued outcome.</summary>
/// <remarks>
/// The model uses the identity link. <c>On</c> copies the observations and builds a specification.
/// Passing one series directly as the predictor omits the intercept. For a line with an intercept
/// use <c>Intercept + Effect(x)</c> in C# or <c>Intercept + Effect x</c> in F#.
/// </remarks>
public sealed class GaussianSeries
{
    private readonly Func<GaussianResponse> _read;

    internal GaussianSeries(Func<GaussianResponse> read) => _read = read;

    /// <summary>Snapshots responses and predictors, including the training transformations.</summary>
    /// <remarks>
    /// The model has an intercept only if the terms include <see cref="SeriesFormula.Intercept"/>. R and Patsy add one to
    /// <c>y ~ x</c>, so write that model as <c>Intercept + x</c>.
    /// Without an intercept, each category needs a chosen <see cref="Coding"/>, unless one category uses
    /// <see cref="Coding.Indicators"/> to estimate every level. Treatment coding then fixes the reference level at zero,
    /// and sum coding makes the level effects add to zero.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The terms are not valid together, or there is no intercept and a category has no chosen coding.
    /// </exception>
    public RegressionSpec On(SeriesTerms terms, Link link = Link.Identity, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return FormulaPlan.Bind(terms, _read(), link, offset);
    }

    /// <summary>Binds a single predictor without an intercept.</summary>
    /// <remarks>
    /// This is <c>y ~ 0 + x</c> in R and Patsy. For their <c>y ~ x</c>, add <see cref="SeriesFormula.Intercept"/>.
    /// Use this for a numeric series. A categorical series is an error here, because it has no intercept and no chosen
    /// coding. Add <see cref="SeriesFormula.Intercept"/>, or choose a coding with
    /// <see cref="SeriesFormula.Categorical{T}"/>. To add an offset, wrap the series in
    /// <see cref="SeriesFormula.Effect{T}"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The series is categorical, or it is not numeric.</exception>
    public RegressionSpec On<T>(IReadOnlySeries<T> series) where T : notnull, IEquatable<T> =>
        On(SeriesFormula.Effect(series));
}
