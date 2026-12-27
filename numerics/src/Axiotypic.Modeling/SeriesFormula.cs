// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling.Formulas;

/// <summary>Predictors that refer directly to Numerics series until the specification is bound.</summary>
public class SeriesTerms
{
    internal SeriesTerms(FormulaTerm[] terms) => Terms = terms;
    internal FormulaTerm[] Terms { get; }

    /// <summary>Combines two collections of predictors.</summary>
    public static SeriesTerms operator +(SeriesTerms left, SeriesTerms right) => Add(left, right);

    /// <summary>Combines two collections of predictors.</summary>
    public static SeriesTerms Add(SeriesTerms left, SeriesTerms right) => SeriesFormula.Include(left, right);
}

/// <summary>A single effect over a named series.</summary>
public sealed class SeriesEffect : SeriesTerms
{
    internal SeriesEffect(Predictor input) : base([new FormulaTerm(input)]) => Input = input;
    internal Predictor Input { get; }

    /// <summary>Includes the two main effects and their product.</summary>
    public static SeriesTerms operator *(SeriesEffect left, SeriesEffect right) => Multiply(left, right);

    /// <summary>Includes the two main effects and their product.</summary>
    public static SeriesTerms Multiply(SeriesEffect left, SeriesEffect right) => SeriesFormula.Cross(left, right);
}

/// <summary>A Gaussian response series. The values are copied at On.</summary>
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
        return new FormulaPlan(terms.Terms).Bind(null, _read(), link, offset);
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

/// <summary>A binomial response read when the predictors are bound.</summary>
public sealed class BinomialSeries
{
    private readonly Func<BinomialResponse> _read;

    internal BinomialSeries(Func<BinomialResponse> read) => _read = read;

    /// <summary>Snapshots the counts, design and optional log-odds offsets.</summary>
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
    public RegressionSpec On(SeriesTerms terms, Link link = Link.Logit, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return new FormulaPlan(terms.Terms).Bind(null, _read(), link, offset);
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

/// <summary>A Poisson response read when the predictors are bound.</summary>
public sealed class PoissonSeries
{
    private readonly Func<PoissonResponse> _read;

    internal PoissonSeries(Func<PoissonResponse> read) => _read = read;

    /// <summary>Snapshots the counts, design and optional log offsets.</summary>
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
    public RegressionSpec On(SeriesTerms terms, Link link = Link.Log, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return new FormulaPlan(terms.Terms).Bind(null, _read(), link, offset);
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

/// <summary>Opt-in formula factories and operators on typed series.</summary>
public static class SeriesFormula
{
    /// <summary>Includes a column of ones at position zero.</summary>
    public static SeriesTerms Intercept { get; } = new([new FormulaTerm(null)]);

    /// <summary>Allows the supplied intercept and continuous slopes to vary by group.</summary>
    public static SeriesTerms Varying<T>(SeriesTerms terms, IReadOnlySeries<T> group,
        Covariance covariance = Covariance.Unstructured, T[]? levels = null) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(terms);
        var grouping = Grouping.Create(Name(group), group, levels);
        return new SeriesTerms([FormulaTerm.Varying(terms.Terms, grouping, covariance)]);
    }

    /// <summary>Uses a numeric series of event counts.</summary>
    public static PoissonSeries Poisson<T>(IReadOnlySeries<T> counts) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(counts);
        return new PoissonSeries(() => Response.Poisson(counts));
    }

    /// <summary>Uses one binary observation per row.</summary>
    public static BinomialSeries Bernoulli<T>(IReadOnlySeries<T> outcomes) where T : struct, INumberBase<T>
        => Binomial(outcomes, 1);

    /// <summary>Uses a common positive denominator.</summary>
    public static BinomialSeries Binomial<T>(IReadOnlySeries<T> successes, int trials) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(successes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        return new BinomialSeries(() => Response.Binomial(successes, trials));
    }

    /// <summary>Uses a success series with a separate trial series.</summary>
    public static BinomialSeries Binomial<T, TTrials>(IReadOnlySeries<T> successes, IReadOnlySeries<TTrials> trials)
        where T : struct, INumberBase<T> where TTrials : struct, INumberBase<TTrials>
    {
        ArgumentNullException.ThrowIfNull(successes);
        ArgumentNullException.ThrowIfNull(trials);
        return new BinomialSeries(() => Response.Binomial(successes, trials));
    }

    /// <summary>Uses a numeric response series.</summary>
    public static GaussianSeries Gaussian<T>(IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return new GaussianSeries(() => Response.Gaussian(series));
    }

    /// <summary>Declares a numeric predictor, optionally centering and scaling it at binding time.</summary>
    public static SeriesEffect Continuous<T>(IReadOnlySeries<T> series, Center center = default, Scale scale = default)
        where T : struct, INumberBase<T> => new(Predictor.Continuous(Name(series), series, center, scale));

    /// <summary>Uses the original category metadata or a copy of the supplied levels.</summary>
    public static SeriesEffect Categorical<T>(IReadOnlySeries<T> series, Coding? coding = null, T[]? levels = null)
        where T : notnull, IEquatable<T> => new(Predictor.Categorical(Name(series), series, coding, levels));

    /// <summary>Infers a factor from category metadata, otherwise a continuous effect from numeric values.</summary>
    public static SeriesEffect Effect<T>(IReadOnlySeries<T> series) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.IsCategorical)
        {
            return Categorical(series);
        }

        // Match Numerics' known number types without reflection or dynamic generic instantiation.
        // Continuous<T> remains available for other types implementing generic math.
        return series switch
        {
            IReadOnlySeries<byte> values => Continuous(values),
            IReadOnlySeries<sbyte> values => Continuous(values),
            IReadOnlySeries<short> values => Continuous(values),
            IReadOnlySeries<ushort> values => Continuous(values),
            IReadOnlySeries<int> values => Continuous(values),
            IReadOnlySeries<uint> values => Continuous(values),
            IReadOnlySeries<long> values => Continuous(values),
            IReadOnlySeries<ulong> values => Continuous(values),
            IReadOnlySeries<Int128> values => Continuous(values),
            IReadOnlySeries<UInt128> values => Continuous(values),
            IReadOnlySeries<Half> values => Continuous(values),
            IReadOnlySeries<float> values => Continuous(values),
            IReadOnlySeries<double> values => Continuous(values),
            IReadOnlySeries<decimal> values => Continuous(values),
            IReadOnlySeries<DateTime64> values => Continuous(values),
            IReadOnlySeries<NaInt<byte>> values => Continuous(values),
            IReadOnlySeries<NaInt<sbyte>> values => Continuous(values),
            IReadOnlySeries<NaInt<short>> values => Continuous(values),
            IReadOnlySeries<NaInt<ushort>> values => Continuous(values),
            IReadOnlySeries<NaInt<int>> values => Continuous(values),
            IReadOnlySeries<NaInt<uint>> values => Continuous(values),
            IReadOnlySeries<NaInt<long>> values => Continuous(values),
            IReadOnlySeries<NaInt<ulong>> values => Continuous(values),
            IReadOnlySeries<NaInt<Int128>> values => Continuous(values),
            IReadOnlySeries<NaInt<UInt128>> values => Continuous(values),
            IReadOnlySeries<NaInt<DateTime64>> values => Continuous(values),
            IReadOnlySeries<NaFloat<Half>> values => Continuous(values),
            IReadOnlySeries<NaFloat<float>> values => Continuous(values),
            IReadOnlySeries<NaFloat<double>> values => Continuous(values),
            _ => throw new ArgumentException($"Specify levels for '{Name(series)}' or declare a numeric effect.", nameof(series)),
        };
    }

    /// <summary>Combines the declarations in first-declared order.</summary>
    public static SeriesTerms Include(SeriesTerms left, SeriesTerms right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new SeriesTerms([.. left.Terms, .. right.Terms]);
    }

    /// <summary>Includes two series as main effects.</summary>
    public static SeriesTerms Include<TLeft, TRight>(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right)
        where TLeft : notnull, IEquatable<TLeft> where TRight : notnull, IEquatable<TRight> =>
        Include(Effect(left), Effect(right));

    /// <summary>Includes two series and their interaction.</summary>
    public static SeriesTerms Cross<TLeft, TRight>(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right)
        where TLeft : notnull, IEquatable<TLeft> where TRight : notnull, IEquatable<TRight> =>
        Cross(Effect(left), Effect(right));

    /// <summary>Includes the main effects and their interaction.</summary>
    public static SeriesTerms Cross(SeriesEffect left, SeriesEffect right) =>
        Include(Include(left, right), Interaction(left, right));

    /// <summary>Creates the interaction only. Include both main effects separately.</summary>
    public static SeriesTerms Interaction<TLeft, TRight>(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right)
        where TLeft : notnull, IEquatable<TLeft> where TRight : notnull, IEquatable<TRight> =>
        Interaction(Effect(left), Effect(right));

    /// <summary>Creates the product of two declared effects.</summary>
    public static SeriesTerms Interaction(SeriesEffect left, SeriesEffect right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new SeriesTerms([new FormulaTerm(left.Input, right.Input)]);
    }

    extension<TLeft, TRight>(IReadOnlySeries<TLeft>)
        where TLeft : notnull, IEquatable<TLeft>
        where TRight : notnull, IEquatable<TRight>
    {
        /// <summary>Crosses the series, including both main effects.</summary>
        public static SeriesTerms Multiply(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right) =>
            Cross(left, right);

        /// <summary>Includes the two series as predictors.</summary>
        public static SeriesTerms Add(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right) =>
            Include(left, right);

        /// <summary>Includes both series and their interaction.</summary>
        public static SeriesTerms operator *(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right) =>
            Cross(left, right);

        /// <summary>Includes both series as main effects.</summary>
        public static SeriesTerms operator +(IReadOnlySeries<TLeft> left, IReadOnlySeries<TRight> right) =>
            Include(left, right);
    }

    extension<T>(IReadOnlySeries<T>) where T : notnull, IEquatable<T>
    {
        /// <summary>Declares a varying block with unrestricted covariance.</summary>
        public static SeriesTerms operator |(SeriesTerms terms, IReadOnlySeries<T> group) => Varying(terms, group);

        /// <summary>Declares a varying block with unrestricted covariance.</summary>
        public static SeriesTerms BitwiseOr(SeriesTerms terms, IReadOnlySeries<T> group) => Varying(terms, group);

        /// <summary>Appends a predictor.</summary>
        public static SeriesTerms Add(SeriesTerms left, IReadOnlySeries<T> right) => left + Effect(right);

        /// <summary>Prepends a predictor.</summary>
        public static SeriesTerms Add(IReadOnlySeries<T> left, SeriesTerms right) => Effect(left) + right;

        /// <summary>Includes a predictor after the supplied terms.</summary>
        public static SeriesTerms operator +(SeriesTerms left, IReadOnlySeries<T> right) => left + Effect(right);

        /// <summary>Includes a predictor before the supplied terms.</summary>
        public static SeriesTerms operator +(IReadOnlySeries<T> left, SeriesTerms right) => Effect(left) + right;
    }

    private static string Name(IReadOnlySeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.Name ?? throw new ArgumentException("Supply a named predictor series.", nameof(series));
    }
}
