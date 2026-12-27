// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>Named predictors to resolve against a training frame.</summary>
public class TermSet
{
    internal TermSet(FormulaTerm[] terms) => Terms = terms;
    internal FormulaTerm[] Terms { get; }

    /// <summary>Declares a varying block with unrestricted covariance.</summary>
    public static TermSet operator |(TermSet terms, Grouping group) => BitwiseOr(terms, group);

    /// <summary>Declares a varying block with unrestricted covariance.</summary>
    public static TermSet BitwiseOr(TermSet terms, Grouping group) => Formula.Varying(terms, group);

    /// <summary>Combines declarations without changing either operand.</summary>
    public static TermSet operator +(TermSet left, TermSet right) => Add(left, right);

    /// <summary>Combines two collections of predictors.</summary>
    public static TermSet Add(TermSet left, TermSet right) => Formula.Include(left, right);
}

/// <summary>A single named main effect, eligible for a two-way crossing.</summary>
public sealed class MainEffect : TermSet
{
    internal MainEffect(Predictor input) : base([new FormulaTerm(input)]) => Input = input;
    internal Predictor Input { get; }

    /// <summary>Includes both operands and their interaction.</summary>
    public static TermSet operator *(MainEffect left, MainEffect right) => Multiply(left, right);

    /// <summary>Includes both effects and their product.</summary>
    public static TermSet Multiply(MainEffect left, MainEffect right) => Formula.Cross(left, right);
}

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

/// <summary>A response column awaiting its predictors.</summary>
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

/// <summary>A response column awaiting its predictors.</summary>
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

/// <summary>A binomial recipe awaiting its predictors.</summary>
public sealed class BinomialColumn
{
    private readonly string _successes;
    private readonly BinomialColumns? _columns;
    private readonly Func<IReadOnlyDataFrame, BinomialResponse> _read;

    internal BinomialColumn(string successes, Func<IReadOnlyDataFrame, BinomialResponse> read)
        => (_successes, _read) = (successes, read);

    internal BinomialColumn(CountColumn successes, CountColumn trials)
    {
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

/// <summary>A named column of known contributions to the predictor.</summary>
public sealed class OffsetColumn
{
    internal OffsetColumn(string name, Func<IReadOnlyDataFrame, Offset> read) => (Name, Read) = (name, read);
    internal string Name { get; }
    internal Func<IReadOnlyDataFrame, Offset> Read { get; }
}

/// <summary>An immutable recipe for binding a fresh design and response on each training frame.</summary>
public sealed class RegressionFormula
{
    private readonly FormulaPlan _plan;
    private readonly Func<IReadOnlyDataFrame, Response> _response;
    private readonly Link _link;
    private readonly OffsetColumn? _offset;
    private readonly BinomialColumns? _counts;

    internal RegressionFormula(FormulaPlan plan, Func<IReadOnlyDataFrame, Response> response, OffsetColumn? offset,
        Link link = Link.Identity, BinomialColumns? counts = null)
        => (_plan, _response, _offset, _link, _counts) = (plan, response, offset, link, counts);

    /// <summary>Reads the named columns and learns transforms from this frame alone.</summary>
    public RegressionSpec Bind(IReadOnlyDataFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return _plan.Bind(frame, _response(frame), _link, _offset?.Read(frame));
    }

    /// <summary>Describes this formula as data, which an <see cref="AnalysisPlan"/> can check and save.</summary>
    /// <exception cref="NotSupportedException">The formula has a part that a plan cannot hold.</exception>
    /// <exception cref="ArgumentException">A category has no levels of its own, or its levels do not suit its coding.</exception>
    internal PlanFormula Describe() =>
        _counts is null ? throw new NotSupportedException(
            "A plan needs a binomial formula with a column of successes and a column of trials.")
        : _offset is not null ? throw new NotSupportedException("A plan cannot hold a formula with an offset.")
        : _plan.Describe(_counts);
}
