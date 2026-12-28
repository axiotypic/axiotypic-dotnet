// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Factories for reusable regression formulas over typed frame columns.</summary>
public static class Formula
{
    /// <summary>Includes a column of ones at position zero. Omit it for no intercept.</summary>
    /// <remarks>
    /// Without it, each category needs a chosen <see cref="Coding"/>, unless one category uses
    /// <see cref="Coding.Indicators"/>.
    /// </remarks>
    public static TermSet Intercept { get; } = new([new FormulaTerm(null)]);

    /// <summary>Declares a named grouping column, optionally supplying the key order.</summary>
    public static Grouping Group<T>(string name, T[]? levels = null) where T : notnull, IEquatable<T> =>
        Grouping.Create<T>(name, null, levels);

    /// <summary>Allows the supplied intercept and continuous slopes to vary by group.</summary>
    public static TermSet Varying(TermSet terms, Grouping group, Covariance covariance = Covariance.Unstructured)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(group);
        return new TermSet([FormulaTerm.Varying(terms.Terms, group, covariance)]);
    }

    /// <summary>Declares a numeric predictor. Each bind learns its own center and divisor.</summary>
    public static MainEffect Continuous<T>(string name, Center center = default, Scale scale = default)
        where T : struct, INumberBase<T> =>
        new(Predictor.Continuous<T>(name, null, center, scale));

    /// <summary>Declares a factor. Explicit levels are copied, otherwise the training series supplies them.</summary>
    public static MainEffect Categorical<T>(string name, Coding? coding = null, T[]? levels = null)
        where T : notnull, IEquatable<T> =>
        new(Predictor.Categorical(name, null, coding, levels));

    /// <summary>Combines terms in first-declared order, normalizing duplicates at On.</summary>
    public static TermSet Include(TermSet left, TermSet right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new TermSet([.. left.Terms, .. right.Terms]);
    }

    /// <summary>Includes both main effects and their interaction.</summary>
    public static TermSet Cross(MainEffect left, MainEffect right) =>
        Include(Include(left, right), Interaction(left, right));

    /// <summary>Declares only the product. Both main effects must appear in the complete formula.</summary>
    public static TermSet Interaction(MainEffect left, MainEffect right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new TermSet([new FormulaTerm(left.Input, right.Input)]);
    }

    /// <summary>Selects a double-valued Gaussian response.</summary>
    public static GaussianColumn Gaussian(string name) => Gaussian<double>(name);

    /// <summary>Selects a typed numeric Gaussian response.</summary>
    public static GaussianColumn Gaussian<T>(string name) where T : struct, INumberBase<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new GaussianColumn(name, frame => Response.Gaussian(frame.RequireUniqueSeries<T>(name)));
    }

    /// <summary>Selects an Int32 column of event counts.</summary>
    public static PoissonColumn Poisson(string name) => Poisson<int>(name);

    /// <summary>Selects a typed column of event counts.</summary>
    public static PoissonColumn Poisson<T>(string name) where T : struct, INumberBase<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new PoissonColumn(name, frame => Response.Poisson(frame.RequireUniqueSeries<T>(name)));
    }

    /// <summary>Selects a double-valued exposure to log at binding.</summary>
    public static OffsetColumn LogExposure(string name) => LogExposure<double>(name);

    /// <summary>Selects a typed exposure to validate and log at binding.</summary>
    public static OffsetColumn LogExposure<T>(string name) where T : struct, INumberBase<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new OffsetColumn(name, frame => Offset.LogExposure(frame.RequireUniqueSeries<T>(name)));
    }

    /// <summary>Declares a binary Int32 column.</summary>
    public static BinomialColumn Bernoulli(string outcomes) => Binomial(outcomes, 1);

    /// <summary>Declares an Int32 count column with a common denominator.</summary>
    public static BinomialColumn Binomial(string successes, int trials)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(successes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        return new BinomialColumn(successes, frame => Response.Binomial(frame.RequireUniqueSeries<int>(successes), trials));
    }

    /// <summary>Declares successes and denominators stored in Int32 columns.</summary>
    public static BinomialColumn Binomial(string successes, string trials) => Binomial<int, int>(successes, trials);

    /// <summary>Declares two typed count columns to be checked at binding.</summary>
    public static BinomialColumn Binomial<T, TTrials>(string successes, string trials)
        where T : struct, INumberBase<T> where TTrials : struct, INumberBase<TTrials>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(successes);
        ArgumentException.ThrowIfNullOrWhiteSpace(trials);
        return new BinomialColumn(new CountColumn<T>(successes, nameof(successes)), new CountColumn<TTrials>(trials, nameof(trials)));
    }

    /// <summary>Selects a double-valued fixed offset.</summary>
    public static OffsetColumn FixedOffset(string name) => FixedOffset<double>(name);

    /// <summary>Selects a typed numeric fixed offset.</summary>
    public static OffsetColumn FixedOffset<T>(string name) where T : struct, INumberBase<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new OffsetColumn(name, frame => Offset.Fixed(frame.RequireUniqueSeries<T>(name)));
    }
}
