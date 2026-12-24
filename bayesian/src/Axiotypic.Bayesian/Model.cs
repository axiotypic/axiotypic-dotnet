// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>A named positive vector length, with an optional name for each element.</summary>
public sealed class Dimension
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
public sealed class Normal : RealDistribution
{
    private readonly Expr _mean;
    private readonly Expr _sd;

    /// <summary>Specifies a fixed mean and positive standard deviation.</summary>
    public Normal(double mean, double sd) : this(DistributionInputs.Constant(mean, nameof(mean)), DistributionInputs.Constant(sd, nameof(sd)))
    {
    }

    /// <summary>Specifies a mean and standard deviation that can depend on other parameters.</summary>
    public Normal(Expr mean, Expr sd) : base(mean, sd)
    {
        ArgumentNullException.ThrowIfNull(mean);
        ArgumentNullException.ThrowIfNull(sd);
        DistributionInputs.CheckPositive(sd, nameof(sd));
        _mean = mean;
        _sd = sd;
    }

    internal override string Name => "Normal";
    internal override Support Support => Support.Real;
    internal override string Range => "finite";
    internal override Expr Mean => _mean;
    internal override string InputName => "scale";

    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(LogTerms(values));

    internal override bool Contains(double value) => true;

    internal override Expr ObservedTerms(Expr observed) => LogTerms(observed);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        Math.FusedMultiplyAdd(inputs[1], NormalDistribution.Standard.Sample(rng), inputs[0]);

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

    /// <summary>Declares independent values with any continuous prior.</summary>
    /// <param name="name">The name of the parameter.</param>
    /// <param name="prior">The distribution. Its inputs can depend on parameters that are already declared.</param>
    /// <param name="dimension">The elements, or null for one value.</param>
    /// <returns>The values, on the scale of the prior.</returns>
    /// <remarks>
    /// The sampler moves along the whole real line. The model therefore chooses a coordinate from the values that the
    /// prior allows, and adds the change of variables to the density. The coordinate is the value itself for any real
    /// number, the logarithm for a positive number and the log odds for a number between 0 and 1.
    /// </remarks>
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension = null) =>
        DeclarePrior(name, prior, dimension, null);

    private Expr DeclarePrior(string name, RealDistribution prior, Dimension? dimension, DesignSchema? schema)
    {
        ArgumentNullException.ThrowIfNull(prior);
        CheckInputs(prior, dimension?.Length ?? 1, nameof(prior), dimension);
        // Build the density first. A caller's function can fail, and the model must then stay as it was.
        var before = State;
        var coordinates = Coordinates(dimension);
        var values = prior.Support.Values(coordinates);
        var factor = prior.LogDensity(coordinates, values);
        CheckUnchanged(before, prior, nameof(prior));
        Declare(name, coordinates, dimension, prior.Support.Transform, new ParameterPrior(prior), schema);
        AddFactor(factor);
        return values;
    }

    // What changes whenever a declaration changes the model.
    private (int, int, object) State => (_count, _names.Count, _densityId);

    // Checks a distribution before the model changes.
    private void CheckInputs(RealDistribution distribution, int count, string parameter, Dimension? dimension = null)
    {
        var before = State;
        distribution.Validate(_owner, count, parameter, dimension);
        CheckUnchanged(before, distribution, parameter);
    }

    private void CheckUnchanged((int, int, object) before, RealDistribution distribution, string parameter)
    {
        if (before != State)
        {
            throw new ArgumentException(
                $"The density function of '{distribution.Name}' changed the model. Declare everything before you use it.",
                parameter);
        }
    }

    /// <summary>Declares a Gaussian coefficient vector in schema order.</summary>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, Normal prior)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var values = DeclarePrior(name, prior, new Dimension("coefficient", schema.ColumnCount), schema);
        return new CoefficientExpr(schema, values);
    }

    /// <summary>Copies observations and adds their independent log likelihoods, with every constant.</summary>
    /// <remarks>
    /// Each value must be one that the distribution can give. A <see cref="HalfNormal"/> value is 0 or more, a
    /// <see cref="LogNormal"/> value is more than 0, and a <see cref="Beta"/> value is more than 0 and less than 1.
    /// </remarks>
    /// <exception cref="ArgumentException">A value is not finite, or the distribution cannot give it.</exception>
    public void Observe(string name, RealDistribution likelihood, ReadOnlySpan<double> observed)
    {
        ArgumentNullException.ThrowIfNull(likelihood);
        CheckInputs(likelihood, observed.Length, nameof(likelihood));
        var data = Expr.Constant(observed, nameof(observed));
        likelihood.CheckObserved(data.Data!, nameof(observed));
        var before = State;
        var terms = likelihood.ObservedTerms(data);
        CheckUnchanged(before, likelihood, nameof(likelihood));
        Reserve(name);
        _outcomes.Add(new(name, observed.Length, likelihood.Mean, null, Distribution: likelihood));
        _observations.Add(new(name, likelihood.Name, LikelihoodKind.Density, terms, data.Data!, null));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Converts observations of any number type to doubles and adds their independent log likelihoods.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// A value is missing, not finite or out of range for a double, or the distribution cannot give it.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe<T>(string name, RealDistribution likelihood, ReadOnlySpan<T> observed)
        where T : struct, INumberBase<T> =>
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
        likelihood.Validate(_owner, counts.Count, nameof(likelihood));
        CountDistribution.CheckComplete(counts);
        var outcome = OutcomeSpec.Counts(name, likelihood, counts.Trials.ToArray());
        AddCounts(likelihood, likelihood.LogTerms(counts), counts, outcome);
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
        likelihood.Validate(_owner, counts.Count, nameof(likelihood));
        CountDistribution.CheckComplete(counts);
        AddBinomial(name, likelihood, counts);
    }

    /// <summary>Adds a log likelihood of your own for each observation, such as that of a mixture of counts.</summary>
    /// <remarks>
    /// The terms join the density, and <see cref="LogLikelihood"/> gives them for leave-one-out scores. Prior draws of the
    /// parameters still work. The library cannot draw a response from log likelihoods, so <see cref="Simulate"/> throws
    /// <see cref="InvalidOperationException"/>, and <see cref="Predict"/> leaves the response out.
    /// <para>
    /// Include every constant, and give each observation its own term. The library cannot check either. For continuous data
    /// a <see cref="CustomDistribution"/> does more.
    /// </para>
    /// </remarks>
    /// <param name="name">The name of the response.</param>
    /// <param name="logLikelihoods">The natural logarithm of the likelihood of each observation, in order.</param>
    /// <param name="kind">Whether each term is the logarithm of a probability, as for counts, or of a density.</param>
    /// <param name="observed">
    /// The observations. The density does not use them. <see cref="ModelComparison"/> checks that two models have the same
    /// ones. The conversion to doubles can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The number of terms and observations differ, the terms belong to another model, the name is blank or in use, or an
    /// observation is missing or not finite.
    /// </exception>
    public void ObserveLogLikelihoods<T>(string name, Expr logLikelihoods, LikelihoodKind kind, ReadOnlySpan<T> observed)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(logLikelihoods);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        var data = Expr.Constant(NumericValues.ToDoubles(observed, nameof(observed)), nameof(observed)).Data!;
        if (logLikelihoods.Owner is not null && logLikelihoods.Owner != _owner)
        {
            throw new ArgumentException("Use an expression from this model.", nameof(logLikelihoods));
        }

        if (logLikelihoods.Length != data.Length)
        {
            throw new ArgumentException($"Supply one log likelihood for each observation. There are {logLikelihoods.Length} " +
                $"terms and {data.Length} observations.", nameof(logLikelihoods));
        }

        Reserve(name);
        _outcomes.Add(OutcomeSpec.WithoutDistribution(name, data.Length));
        _observations.Add(new(name, "Custom", kind, logLikelihoods, data, null));
        AddFactor(Functions.Sum(logLikelihoods));
    }

    private void AddBinomial(string name, BinomialLikelihood likelihood, BinomialResponse counts) =>
        AddCounts(likelihood, likelihood.LogTerms(counts), counts,
            OutcomeSpec.Counts(name, likelihood, counts.Trials.ToArray()));

    private void AddCounts(CountDistribution likelihood, Expr terms, BinomialResponse counts, OutcomeSpec outcome)
    {
        Reserve(outcome.Name);
        var hits = Array.ConvertAll(counts.Successes.ToArray(), x => (double)x);
        _outcomes.Add(outcome);
        _observations.Add(new(outcome.Name, likelihood.Name, LikelihoodKind.Probability, terms, hits, outcome.Trials));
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
            _outcomes.Add(new(name, events.Count, Functions.Exp(eta), null));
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

        Observe(name, RegressionResponse(mean, standardDeviation, response.Count), response.Values);
    }

    // Checks the inputs of a Gaussian regression here, so that an error names what the caller passed.
    private Normal RegressionResponse(Expr mean, Expr standardDeviation, int rows)
    {
        DistributionInputs.CheckPositive(standardDeviation, nameof(standardDeviation));
        DistributionInputs.Validate(_owner, rows, null, "coefficients", mean);
        DistributionInputs.Validate(_owner, rows, null, nameof(standardDeviation), mean, standardDeviation);
        return new Normal(mean, standardDeviation);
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
        Observe(name, RegressionResponse(Functions.Dot(design, coefficients), standardDeviation, design.RowCount), observed);
    }

    /// <summary>Adds one scalar log factor. Use <see cref="Functions.Sum"/> for vector contributions.</summary>
    /// <remarks>
    /// After one call, <see cref="SamplePrior"/> throws for the whole model, because the library cannot draw from a density
    /// alone. For a prior or a likelihood with separate values, a <see cref="CustomDistribution"/> keeps prior draws, simulated
    /// outcomes and leave-one-out scores.
    /// </remarks>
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

        dimension ??= value.GroupDimension;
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
        var node = Coordinates(dimension);
        Declare(name, node, dimension, transform, prior, schema);
        return node;
    }

    // The coordinates of the next parameter, which the model does not have yet.
    private Expr Coordinates(Dimension? dimension) =>
        new(Operation.Parameter, dimension?.Length ?? 1, owner: _owner, offset: _count, dimension: dimension);

    private void Declare(string name, Expr node, Dimension? dimension, ParameterTransform transform, ParameterPrior prior,
        DesignSchema? schema)
    {
        var next = checked(_count + node.Length);
        Reserve(name);
        _priors.Add(prior);
        _parameters.Add(new ParameterBlock(name, _count, node.Length, dimension, transform, schema));
        _count = next;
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

/// <summary>How to draw a block. Neither value is set for a parameter without a prior.</summary>
internal readonly record struct ParameterPrior(RealDistribution? Distribution = null, double[]? PartialShapes = null);

internal sealed record NamedOutput(string Name, Expr Expression, Dimension? Dimension)
{
    /// <summary>Gets the local design column that a group effect multiplies, or null for any other output.</summary>
    internal DesignColumn? EffectColumn { get; init; }

    /// <summary>Gets whether this is a latent curve. A calculation can share the dimension of a curve and is not one.</summary>
    internal bool IsCurve { get; init; }
}
