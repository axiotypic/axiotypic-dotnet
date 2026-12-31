// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Formulas;

/// <summary>Builds regression specifications directly from named series.</summary>
/// <remarks>
/// These factories refer to series you already have. <c>On</c> reads the data and creates a
/// <see cref="RegressionSpec"/>. Use <c>Effect</c> to turn a series into a formula term.
/// A declared category set takes precedence over numeric storage. Include <see cref="Intercept"/>
/// explicitly to let a fitted line have a nonzero intercept.
/// </remarks>
/// <example>
/// A line with an intercept and one slope has two columns. The formula supplies the design.
/// The coefficients below are supplied by the caller to evaluate 2 + 3x.
/// <code language="csharp">
/// using System;
/// using Axiotypic.DataFrames;
/// using Axiotypic.Statistics.Modeling;
/// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
///
/// var x = Series.Create([1d, 2, 3], name: "x");
/// var y = Series.Create([4d, 9, 11], name: "score");
/// var spec = Gaussian(y).On(Intercept + x);
/// var beta = spec.Design.Schema.BindCoefficients([2, 3]);
/// var means = spec.PredictMean(beta); // [5, 8, 11]
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let x = Series.Create([| 1.; 2.; 3. |], name = "x")
/// let y = Series.Create([| 4.; 9.; 11. |], name = "score")
/// let spec = Gaussian(y).On(Intercept + Effect x)
/// let beta = spec.Design.Schema.BindCoefficients(ReadOnlySpan [| 2.; 3. |])
/// let means = spec.PredictMean beta // [| 5.; 8.; 11. |]
/// </code>
/// </example>
public static class SeriesFormula
{
    /// <summary>Includes a column of ones at position zero.</summary>
    public static SeriesTerms Intercept { get; } = new([new FormulaTerm(null)]);

    /// <summary>Allows the supplied intercept and continuous slopes to vary by group.</summary>
    public static SeriesTerms Varying<T>(SeriesTerms terms, IReadOnlySeries<T> group,
        Covariance covariance = Covariance.Unstructured, T[]? levels = null) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(terms);
        var grouping = Grouping.Create(DesignMatrixBuilder.SeriesName(group), group, levels);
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
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        return new BinomialSeries(() => Response.Bernoulli(outcomes));
    }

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
        where T : struct, INumberBase<T> => new(Predictor.Continuous(DesignMatrixBuilder.SeriesName(series), series, center, scale));

    /// <summary>Uses the original category metadata or a copy of the supplied levels.</summary>
    public static SeriesEffect Categorical<T>(IReadOnlySeries<T> series, Coding? coding = null, T[]? levels = null)
        where T : notnull, IEquatable<T> => new(Predictor.Categorical(DesignMatrixBuilder.SeriesName(series), series, coding, levels));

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
            _ => throw new ArgumentException(
                $"Specify levels for '{MessageText.Describe(DesignMatrixBuilder.SeriesName(series))}' or declare a " +
                "numeric effect.",
                nameof(series)),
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
    /// <remarks>
    /// For a numeric predictor and a factor, the main effects allow different intercepts
    /// and a common slope. The interaction also allows the slope to differ by level.
    /// Use <c>Cross(age, group)</c> in C# or F# to include all three terms.
    /// </remarks>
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
}
