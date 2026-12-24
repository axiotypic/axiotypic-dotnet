// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>A named positive vector length, with an optional name for each element.</summary>
public sealed partial class Dimension
{
    // The text of each group key, or an empty array if two keys give the same text. Null until a summary needs it.
    private string[]? _keyTexts;

    /// <summary>Creates a named dimension.</summary>
    public Dimension(string name, int length)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        Name = name;
        Length = length;
    }

    /// <summary>Creates a named dimension with a name for each element, in order. A summary shows these names.</summary>
    /// <remarks>The constructor copies the names. They are compared exactly, so <c>North</c> and <c>north</c> differ.</remarks>
    /// <exception cref="ArgumentException">There are no names, or one is null, blank or repeated.</exception>
    public Dimension(string name, IReadOnlyList<string> elementNames)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(elementNames);
        string[] names = [.. elementNames];
        if (names.Length == 0)
        {
            throw new ArgumentException("Supply at least one element name.", nameof(elementNames));
        }

        var seen = new HashSet<string>(names.Length, StringComparer.Ordinal);
        for (var i = 0; i < names.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(names[i]))
            {
                throw new ArgumentException($"The element name at position {i} is missing.", nameof(elementNames));
            }

            if (!seen.Add(names[i]))
            {
                throw new ArgumentException($"The element name '{names[i]}' is repeated.", nameof(elementNames));
            }
        }

        Name = name;
        Length = names.Length;
        ElementNames = Array.AsReadOnly(names);
    }

    private Dimension(Dimension names, Dimension origin)
    {
        (Name, Length, ElementNames) = (names.Name, names.Length, names.ElementNames);
        (HasTrainingRows, Basis, Kernel) = (origin.HasTrainingRows, origin.Basis, origin.Kernel);
    }

    /// <summary>Creates a named dimension tied to the exact lookup used by the supplied groups.</summary>
    /// <remarks>
    /// A summary shows each group key as text that does not depend on the current culture. Dates have their ISO 8601
    /// form. Two keys of your own type can give the same text. The summary then shows positions for all of them.
    /// </remarks>
    public static Dimension ForGroups(GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return new Dimension(groups.Name, groups.Count) { Groups = groups };
    }

    /// <summary>Gets the fitted membership for group dimensions.</summary>
    public GroupIndex? Groups { get; private init; }

    // A saved file must say that it holds a value for each training row.
    internal bool HasTrainingRows { get; init; }

    // What a file must know about recorded values stays with them under any name and dimension.
    internal static Dimension? ForRecord(Dimension? chosen, Dimension? origin) =>
        origin is not ({ HasTrainingRows: true } or { Basis: not null }) ? chosen
            : chosen is null || chosen == origin ? origin : new Dimension(chosen, origin);

    /// <summary>Gets the dimension name.</summary>
    public string Name { get; }
    /// <summary>Gets the number of elements.</summary>
    public int Length { get; }
    /// <summary>Gets the element names that the caller supplied, or null. For groups, see the keys in <see cref="Groups"/>.</summary>
    public IReadOnlyList<string>? ElementNames { get; }

    /// <summary>Gets the text that identifies an element, or null if only its position does.</summary>
    internal string? ElementLabel(int element)
    {
        if (Groups is null)
        {
            return ElementNames?[element];
        }

        var texts = _keyTexts ??= KeyTexts(Groups);
        return texts.Length == 0 ? null : texts[element];
    }

    /// <summary>Finds whether the other dimension has the element names of this one in another order.</summary>
    internal bool Reorders(Dimension other)
    {
        if (ElementNames is null || other.Length != Length)
        {
            return false;
        }

        var labels = new string?[Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = other.ElementLabel(i);
        }

        return !ElementNames.SequenceEqual(labels) && new HashSet<string?>(ElementNames, StringComparer.Ordinal).SetEquals(labels);
    }

    private static string[] KeyTexts(GroupIndex groups)
    {
        var texts = new string[groups.Count];
        var seen = new HashSet<string>(texts.Length, StringComparer.Ordinal);
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i] = groups.KeyText(i);
            if (!seen.Add(texts[i]))
            {
                return [];
            }
        }

        return texts;
    }
}

/// <summary>Mapping from a parameter to its unconstrained coordinate.</summary>
public enum ParameterTransform
{
    /// <summary>The coordinate is the parameter itself.</summary>
    Identity,
    /// <summary>The coordinate is the natural logarithm of the parameter.</summary>
    Log,
    /// <summary>The coordinate is the log odds of the parameter, which lies between 0 and 1.</summary>
    Logit,
}

/// <summary>A block in declaration order. Coefficient blocks retain their design schema and column labels.</summary>
public sealed record ParameterBlock(string Name, int Offset, int Length, Dimension? Dimension,
    ParameterTransform Transform, DesignSchema? Schema);

/// <summary>Symbolic coefficients tied to one design schema.</summary>
public sealed class CoefficientExpr
{
    internal CoefficientExpr(DesignSchema schema, Expr values) => (Schema, Values) = (schema, values);
    /// <summary>Gets the originating design schema.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the graph expression in schema column order.</summary>
    public Expr Values { get; }
}

/// <summary>Independent Gaussian values with a common or elementwise mean and standard deviation.</summary>
public sealed class Normal
{
    private readonly Expr _mean;
    private readonly Expr _sd;

    /// <summary>Specifies a fixed mean and positive standard deviation.</summary>
    public Normal(double mean, double sd) : this(Expr.Constant(mean), Expr.Constant(sd))
    {
    }

    /// <summary>Specifies a mean and standard deviation that can depend on other parameters.</summary>
    public Normal(Expr mean, Expr sd)
    {
        ArgumentNullException.ThrowIfNull(mean);
        ArgumentNullException.ThrowIfNull(sd);
        DistributionInputs.CheckPositive(sd, nameof(sd));
        _mean = mean;
        _sd = sd;
    }

    internal Expr Mean => _mean;
    internal Expr StandardDeviation => _sd;

    internal void Validate(object owner, int count, Dimension? dimension = null) =>
        DistributionInputs.Validate(owner, count, dimension, _mean, _sd);

    internal Expr LogDensity(Expr values) => Functions.Sum(LogTerms(values));

    internal Expr LogTerms(Expr values)
    {
        var z = (values - _mean) / _sd;
        return (-0.5 * (z * z)) - Functions.Log(_sd) - (0.5 * Math.Log(2 * Math.PI));
    }
}

/// <summary>Builds a differentiable joint log density from independent factors.</summary>
public sealed partial class Model
{
    private readonly object _owner = new();
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly List<ParameterBlock> _parameters = [];
    private readonly List<NamedOutput> _outputs = [];
    private readonly List<ParameterPrior> _priors = [];
    private readonly List<OutcomeSpec> _outcomes = [];
    private bool _hasCustomDensity;
    private int _count;
    private Expr? _target;
    private object _densityId = new();
    private readonly List<ObservedFactor> _observations = [];

    /// <summary>Declares unconstrained real coordinates. Supply their log density explicitly.</summary>
    public Expr Parameter(string name, Dimension? dimension = null) => Declare(name, dimension, ParameterTransform.Identity, default);

    /// <summary>Declares real coordinates with independent Gaussian priors.</summary>
    public Expr Parameter(string name, Normal prior, Dimension? dimension = null) =>
        GaussianParameter(name, prior, dimension, null);

    private Expr GaussianParameter(string name, Normal prior, Dimension? dimension, DesignSchema? schema)
    {
        ArgumentNullException.ThrowIfNull(prior);
        prior.Validate(_owner, dimension?.Length ?? 1, dimension);
        var values = Declare(name, dimension, ParameterTransform.Identity, new ParameterPrior(prior), schema);
        AddFactor(prior.LogDensity(values));
        return values;
    }

    /// <summary>Declares a positive scalar on the log scale, including the change-of-variables term.</summary>
    public Expr HalfNormal(string name, double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        return HalfNormal(name, Expr.Constant(scale));
    }

    /// <summary>Declares independent positive values on the log scale, with a common or elementwise half-normal scale.</summary>
    /// <remarks>
    /// The scale can depend on parameters that are already declared. It is the standard deviation of the normal
    /// distribution before the sign is dropped. Without a dimension this declares one value.
    /// </remarks>
    public Expr HalfNormal(string name, Expr scale, Dimension? dimension = null)
    {
        ArgumentNullException.ThrowIfNull(scale);
        DistributionInputs.CheckPositive(scale, nameof(scale));
        var prior = new Normal(0, scale);
        var count = dimension?.Length ?? 1;
        prior.Validate(_owner, count, dimension);
        var logValues = Declare(name, dimension, ParameterTransform.Log, new ParameterPrior(prior, Folded: true));
        var values = Functions.Exp(logValues);
        // Each value has its own factor of two and its own change of variables, d exp(u) / du = exp(u).
        AddFactor(prior.LogDensity(values) + (count * Math.Log(2)) + Functions.Sum(logValues));
        return values;
    }

    /// <summary>Declares independent positive values whose logarithms have a Gaussian prior.</summary>
    /// <remarks>
    /// With <paramref name="logMean"/> μ and <paramref name="logSd"/> σ the median is exp(μ), the mean is
    /// exp(μ + σ² / 2) and the variance is (exp(σ²) − 1) exp(2 μ + σ²). The unconstrained coordinate is the logarithm.
    /// Both inputs can depend on parameters that are already declared, with one value for all elements or one each.
    /// Without a dimension this declares one value.
    /// </remarks>
    public Expr LogNormal(string name, Expr logMean, Expr logSd, Dimension? dimension = null)
    {
        ArgumentNullException.ThrowIfNull(logMean);
        DistributionInputs.CheckPositive(logSd, nameof(logSd));
        var prior = new Normal(logMean, logSd);
        prior.Validate(_owner, dimension?.Length ?? 1, dimension);
        var logValues = Declare(name, dimension, ParameterTransform.Log, new ParameterPrior(prior));
        // The density of x has a factor 1 / x, and the change of variables d exp(u) / du = exp(u) cancels it.
        AddFactor(prior.LogDensity(logValues));
        return Functions.Exp(logValues);
    }

    /// <summary>Declares independent values between 0 and 1 with a beta prior.</summary>
    /// <remarks>
    /// With shapes α and β the mean is α / (α + β) and the variance is α β / ((α + β)² (α + β + 1)). To set a mean m
    /// and a concentration k = α + β, pass m k and (1 − m) k. The unconstrained coordinate is the log odds. Both shapes
    /// can depend on parameters that are already declared, with one value for all elements or one each. Without a
    /// dimension this declares one value.
    /// </remarks>
    public Expr Beta(string name, Expr alpha, Expr beta, Dimension? dimension = null)
    {
        DistributionInputs.CheckPositive(alpha, nameof(alpha));
        DistributionInputs.CheckPositive(beta, nameof(beta));
        var count = dimension?.Length ?? 1;
        DistributionInputs.Validate(_owner, count, dimension, alpha, beta);
        var logits = Declare(name, dimension, ParameterTransform.Logit,
            new ParameterPrior(Shapes: new BetaShapes(alpha, beta)));
        // One operation holds the density and the change of variables, because their large parts cancel.
        var shapes = new Expr(Operation.Concat, checked(alpha.Length + beta.Length), alpha, beta);
        AddFactor(Functions.Sum(new Expr(Operation.BetaLogit, count, logits, shapes)));
        return Functions.Logistic(logits);
    }

    /// <summary>Declares a Gaussian coefficient vector in schema order.</summary>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, Normal prior)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var values = GaussianParameter(name, prior, new Dimension("coefficient", schema.ColumnCount), schema);
        return new CoefficientExpr(schema, values);
    }

    /// <summary>Copies observations and adds their independent Gaussian log likelihoods.</summary>
    public void Observe(string name, Normal likelihood, ReadOnlySpan<double> observed)
    {
        ArgumentNullException.ThrowIfNull(likelihood);
        likelihood.Validate(_owner, observed.Length);
        var data = Expr.Constant(observed, nameof(observed));
        var terms = likelihood.LogTerms(data);
        Reserve(name);
        _outcomes.Add(new(name, observed.Length, likelihood.Mean, likelihood.StandardDeviation, null));
        _observations.Add(new(name, "Normal", LikelihoodKind.Density, terms, data.Data!, null));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Converts observations of any number type to doubles and adds their independent Gaussian log likelihoods.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public void Observe<T>(string name, Normal likelihood, ReadOnlySpan<T> observed) where T : struct, INumberBase<T> =>
        Observe(name, likelihood, NumericValues.ToDoubles(observed, nameof(observed)));

    /// <summary>Copies counts and adds their independent beta-binomial log likelihoods, with every constant.</summary>
    /// <remarks>
    /// One count is one observation whatever its number of trials. The same <paramref name="counts"/> in a binomial
    /// regression give a model that <see cref="ModelComparison"/> can compare with this one.
    /// </remarks>
    public void Observe(string name, BetaBinomial likelihood, BinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(likelihood);
        ArgumentNullException.ThrowIfNull(counts);
        likelihood.Validate(_owner, counts.Count);
        CheckComplete(counts);
        var outcome = OutcomeSpec.Counts(name, likelihood, counts.Trials.ToArray());
        AddCounts("BetaBinomial", likelihood.LogTerms(counts), counts, outcome);
    }

    /// <summary>Copies counts and adds their independent binomial log likelihoods, with every constant.</summary>
    /// <remarks>
    /// With the logit of a logistic regression this gives the same density as the overload that takes a
    /// <see cref="RegressionSpec"/>. One count is one observation whatever its number of trials.
    /// </remarks>
    public void Observe(string name, BinomialLikelihood likelihood, BinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(likelihood);
        ArgumentNullException.ThrowIfNull(counts);
        likelihood.Validate(_owner, counts.Count);
        CheckComplete(counts);
        AddBinomial(name, likelihood, counts);
    }

    private static void CheckComplete(BinomialResponse counts)
    {
        for (var i = 0; i < counts.Count; i++)
        {
            if (counts.MissingSuccesses[i] || counts.MissingTrials[i])
            {
                throw new ArgumentException($"Missing count at row {i}.", nameof(counts));
            }
        }
    }

    private void AddBinomial(string name, BinomialLikelihood likelihood, BinomialResponse counts) =>
        AddCounts("Binomial", likelihood.LogTerms(counts), counts,
            OutcomeSpec.Counts(name, likelihood, counts.Trials.ToArray()));

    private void AddCounts(string distribution, Expr terms, BinomialResponse counts, OutcomeSpec outcome)
    {
        Reserve(outcome.Name);
        var hits = Array.ConvertAll(counts.Successes.ToArray(), x => (double)x);
        _outcomes.Add(outcome);
        _observations.Add(new(outcome.Name, distribution, LikelihoodKind.Probability, terms, hits, outcome.Trials));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Adds a binomial or Poisson likelihood with its normalizing constants.</summary>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients)
        => ObserveCounts(name, spec, coefficients, null);

    /// <summary>Adds a hierarchical likelihood. Supply a residual standard deviation for Gaussian observations.</summary>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, Expr? standardDeviation = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (varying.IsEmpty)
        {
            throw new ArgumentException("Supply the declared group effects.", nameof(varying));
        }

        ObserveRegression(name, spec, coefficients, standardDeviation, null, varying);
    }

    private void ObserveCounts(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? additionalPredictor,
        ReadOnlySpan<GroupEffect> varying = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (spec.Response is not (BinomialResponse or PoissonResponse))
        {
            throw new ArgumentException("Expected a binomial or Poisson response.", nameof(spec));
        }

        if (coefficients.Values.Owner != _owner)
        {
            throw new ArgumentException("Use coefficients from this model.", nameof(coefficients));
        }

        if (spec.Missing.Count != 0)
        {
            var missing = spec.Missing[0];
            throw new ArgumentException($"Missing '{missing.Input}' at row {missing.Row}.", nameof(spec));
        }

        var eta = spec.LinearPredictor(spec.Design, coefficients, spec.Offset, additionalPredictor, varying, training: true);
        if (spec.Response is PoissonResponse events)
        {
            var y = new double[events.Count];
            var factorials = new double[events.Count];
            for (var i = 0; i < events.Count; i++)
            {
                y[i] = events.Counts[i];
                factorials[i] = events.LogFactorial(i);
            }

            var terms = Expr.Constant(y) * eta - Functions.Exp(eta) - Expr.Constant(factorials);
            Reserve(name);
            _outcomes.Add(new(name, events.Count, Functions.Exp(eta), null, null));
            _observations.Add(new(name, "Poisson", LikelihoodKind.Probability, terms, y, null));
            AddFactor(Functions.Sum(terms));
            return;
        }

        AddBinomial(name, BinomialLikelihood.FromLogit(eta), (BinomialResponse)spec.Response);
    }

    /// <summary>Adds a regression likelihood with optional hand-built deviations. Only Gaussian data use a scale.</summary>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? standardDeviation = null,
        Expr? additionalPredictor = null) =>
        ObserveRegression(name, spec, coefficients, standardDeviation, additionalPredictor, default);

    private void ObserveRegression(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? standardDeviation,
        Expr? additionalPredictor, ReadOnlySpan<GroupEffect> varying)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Response is not GaussianResponse response)
        {
            if (standardDeviation is not null)
            {
                throw new ArgumentException("Only Gaussian observations use a standard deviation.", nameof(standardDeviation));
            }

            ObserveCounts(name, spec, coefficients, additionalPredictor, varying);
            return;
        }

        if (spec.Missing.Count != 0)
        {
            var missing = spec.Missing[0];
            throw new ArgumentException($"Missing '{missing.Input}' at row {missing.Row}.", nameof(spec));
        }

        ArgumentNullException.ThrowIfNull(standardDeviation);
        DistributionInputs.CheckPositive(standardDeviation, nameof(standardDeviation));
        var mean = spec.PredictMean(spec.Design, coefficients, spec.Offset, additionalPredictor, varying, training: true);

        Observe(name, new Normal(mean, standardDeviation), response.Values);
    }

    /// <summary>Adds a Gaussian likelihood using a design and coefficients from the same schema.</summary>
    public void Observe(string name, DesignMatrix design, CoefficientExpr coefficients,
        ReadOnlySpan<double> observed, Expr standardDeviation)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (observed.Length != design.RowCount)
        {
            throw new ArgumentException("Supply one observation per design row.", nameof(observed));
        }

        DistributionInputs.CheckPositive(standardDeviation, nameof(standardDeviation));
        Observe(name, new Normal(Functions.Dot(design, coefficients), standardDeviation), observed);
    }

    /// <summary>Adds one scalar log factor. Use <see cref="Functions.Sum"/> for vector contributions.</summary>
    public void AddLogDensity(Expr factor)
    {
        AddFactor(factor);
        _hasCustomDensity = true;
    }

    private void AddFactor(Expr factor)
    {
        ArgumentNullException.ThrowIfNull(factor);
        if (factor.Length != 1 || (factor.Owner is not null && factor.Owner != _owner))
        {
            throw new ArgumentException("Expected a scalar expression from this model.", nameof(factor));
        }

        _target = _target is null ? factor : _target + factor;
        _densityId = new object();
    }

    /// <summary>Records an expression to evaluate on each retained joint draw, outside the density.</summary>
    /// <remarks>
    /// If the dimension has element names, a parameter in the expression cannot have the same names in another order.
    /// Its group keys count as names. To change the order, use <see cref="Functions.Gather"/>.
    /// A curve at its training inputs and the coefficients of an approximate curve stay marked as such under any name.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The expression belongs to another model, the name is blank or in use, or the dimension does not match the expression.
    /// </exception>
    public Expr Deterministic(string name, Expr value, Dimension? dimension = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Owner is not null && value.Owner != _owner)
        {
            throw new ArgumentException("Use an expression from this model.", nameof(value));
        }

        if (dimension is not null && dimension.Length != value.Length)
        {
            throw new ArgumentException("The output must have as many elements as its dimension.", nameof(dimension));
        }

        if (dimension?.Groups is { } groups && (value.GroupDimension is null || !groups.SharesLevels(value.GroupDimension.Groups!)))
        {
            throw new ArgumentException("The output belongs to a different group dimension.", nameof(dimension));
        }

        if (dimension?.ElementNames is not null && value.HasOtherOrder(dimension))
        {
            throw new ArgumentException("A parameter in the expression has the same element names in another order. " +
                "Use the order of the parameter, or change the order of the values with Functions.Gather.", nameof(dimension));
        }

        dimension = Dimension.ForRecord(dimension ?? value.GroupDimension, value.Dimension);
        Reserve(name);
        _outputs.Add(new NamedOutput(name, value, dimension));
        return value;
    }

    /// <summary>Compiles the current graph and draws a named posterior on the declared parameter scales.</summary>
    public Posterior Sample(NutsOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
        => Compile().Sample(options, initialPositions, cancellationToken);

    /// <summary>Captures the current graph and parameter order for concurrent evaluation.</summary>
    public CompiledModel Compile()
    {
        if (_target is null || _count == 0)
        {
            throw new InvalidOperationException("Declare parameters and a log density before compiling.");
        }

        return new CompiledModel(_target, _count, [.. _parameters], [.. _outputs],
            _hasCustomDensity ? null : [.. _priors], [.. _outcomes], [.. _observations], _densityId);
    }

    private Expr Declare(string name, Dimension? dimension, ParameterTransform transform, ParameterPrior prior,
        DesignSchema? schema = null)
    {
        var length = dimension?.Length ?? 1;
        var next = checked(_count + length);
        Reserve(name);
        var node = new Expr(Operation.Parameter, length, owner: _owner, offset: _count, dimension: dimension);
        _priors.Add(prior);
        _parameters.Add(new ParameterBlock(name, _count, length, dimension, transform, schema));
        _count = next;
        return node;
    }

    private void Reserve(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!_names.Add(name))
        {
            throw new ArgumentException($"Duplicate declaration '{name}'.", nameof(name));
        }
    }
}

/// <summary>How to draw a block. A folded normal drops the sign and takes the logarithm.</summary>
internal readonly record struct ParameterPrior(Normal? Gaussian = null, double[]? PartialShapes = null,
    BetaShapes? Shapes = null, bool Folded = false);

internal sealed record NamedOutput(string Name, Expr Expression, Dimension? Dimension)
{
    /// <summary>Gets the local design column that a group effect multiplies, or null for any other output.</summary>
    internal DesignColumn? EffectColumn { get; init; }

    /// <summary>Gets whether this is a latent curve. A calculation can share the dimension of a curve and is not one.</summary>
    internal bool IsCurve { get; init; }
}
