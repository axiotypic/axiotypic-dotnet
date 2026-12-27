// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;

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
        HoldsCoefficients = origin.HoldsCoefficients;
        RowLength = names.RowLength;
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

    // The number of values in each row, such as one count per category. The values of a row are side by side.
    internal int RowLength { get; init; } = 1;

    // What a file must know about recorded values stays with them under any name and dimension.
    // A caller can take the dimension of a curve's coefficients and give it to other values. Those are not coefficients.
    internal static Dimension? ForOtherValues(Dimension? chosen) =>
        chosen is { HoldsCoefficients: true } ? new Dimension(chosen, chosen) { HoldsCoefficients = false } : chosen;

    internal static Dimension? ForRecord(Dimension? chosen, Dimension? origin) =>
        origin is not ({ HasTrainingRows: true } or { Basis: not null }) ? ForOtherValues(chosen)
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
            return RowLength == 1 ? ElementNames?[element] : $"{element / RowLength}, {element % RowLength}";
        }

        var texts = _keyTexts ??= KeyTexts(Groups);
        return texts.Length == 0 ? null : texts[element];
    }

    /// <summary>Gets whether something other than a position identifies each element.</summary>
    internal bool HasLabels => ElementNames is not null || Groups is not null;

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
    /// <summary>The coordinate is the log odds of the fraction of the interval below the parameter.</summary>
    ScaledLogit,
    /// <summary>The columns have different transforms or bounds. Use <see cref="ModelParameter.TransformAt"/> for each.</summary>
    Mixed,
}

/// <summary>
/// A parameter of a compiled model and the place of its unconstrained coordinates. Coefficients retain their design
/// schema and column labels.
/// </summary>
public sealed record ModelParameter(string Name, int Offset, int Length, Dimension? Dimension,
    ParameterTransform Transform, DesignSchema? Schema)
{
    internal Support[]? ColumnSupports { get; init; }
    internal Interval? Bounds { get; init; }

    /// <summary>Gets the lower bound for <see cref="ParameterTransform.ScaledLogit"/>, otherwise null.</summary>
    public double? LowerBound => Bounds?.Lower;
    /// <summary>Gets the upper bound for <see cref="ParameterTransform.ScaledLogit"/>, otherwise null.</summary>
    public double? UpperBound => Bounds?.Upper;

    /// <summary>Returns the transform of one zero-based element, in schema order for coefficients.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The element is outside the block.</exception>
    public ParameterTransform TransformAt(int element) => SupportAt(element).Transform;

    /// <summary>Returns the lower bound of one element with a scaled logit, otherwise null.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The element is outside the block.</exception>
    public double? LowerBoundAt(int element) => SupportAt(element).Bounds?.Lower;

    /// <summary>Returns the upper bound of one element with a scaled logit, otherwise null.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The element is outside the block.</exception>
    public double? UpperBoundAt(int element) => SupportAt(element).Bounds?.Upper;

    internal Support SupportAt(int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, Length);
        return ColumnSupports?[element] ?? new Support(Transform, Bounds);
    }
}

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
    private readonly Expr _standardDeviation;

    /// <summary>Specifies a mean and a positive standard deviation.</summary>
    /// <param name="mean">The mean, as a number or an expression.</param>
    /// <param name="standardDeviation">The standard deviation, as a number or an expression.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or the constant standard deviation is not positive.
    /// </exception>
    public Normal(DistributionInput mean, DistributionInput standardDeviation)
        : base(mean.Named(nameof(mean)), standardDeviation.Named(nameof(standardDeviation)))
    {
        _mean = Inputs[0];
        _standardDeviation = Inputs[1];
        DistributionInputs.CheckPositive(_standardDeviation, nameof(standardDeviation));
    }

    internal override string Name => "Normal";
    internal override Support Support => Support.Real;
    internal override string Range => "finite";
    internal override Expr Mean => _mean;
    internal override string InputName => "scale";

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var density = Functions.Sum(LogTerms(values));
        return (density, density);
    }

    internal override bool Contains(double value) => true;

    internal override Expr ObservedTerms(Expr observed) => LogTerms(observed);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[1] > 0;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        Math.FusedMultiplyAdd(inputs[1], NormalDistribution.Standard.Sample(rng), inputs[0]);

    internal Expr LogTerms(Expr values)
    {
        var z = (values - _mean) / _standardDeviation;
        // Halve before squaring, because a density that fits can have a square that overflows.
        return ((-0.5 * z) * z) - Functions.Log(_standardDeviation) - (0.5 * Math.Log(2 * Math.PI));
    }
}

/// <summary>Builds a differentiable joint log density from independent factors.</summary>
public sealed partial class Model
{
    private readonly object _owner = new();
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly List<ModelParameter> _parameters = [];
    private readonly List<NamedOutput> _outputs = [];
    private readonly List<ParameterPrior> _priors = [];
    private readonly List<OutcomeSpec> _outcomes = [];
    private bool _hasCustomDensity;
    private int _count;
    private Expr? _target;
    private object _densityId = new();
    private readonly List<ObservedFactor> _observations = [];

    /// <summary>Declares real numbers without a prior.</summary>
    /// <param name="name">The name of the parameter.</param>
    /// <param name="dimension">The elements, or null for one value.</param>
    /// <returns>The values.</returns>
    /// <remarks>
    /// Their prior density is flat unless you add one with <see cref="AddLogDensity"/>. <see cref="SamplePrior"/> cannot
    /// draw from a model that has such a parameter. Use
    /// <see cref="Parameter(string, RealDistribution, Dimension?)"/> to declare a parameter with a prior.
    /// <para>
    /// NUTS checks the compiled log density graph after expression simplification. If only <see cref="Functions.Gather"/>
    /// operations read this vector directly, their combined indices must cover every element. Saved outputs and
    /// predictions alone do not count. Compilation and evaluation still allow a partially used vector. This check
    /// cannot prove that the posterior is proper.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The name is blank or in use.</exception>
    public Expr FreeParameter(string name, Dimension? dimension = null)
    {
        var parameter = Declare(name, dimension, Support.Real);
        _priors.Add(default);
        return parameter;
    }

    /// <summary>Declares independent values with any continuous prior.</summary>
    /// <param name="name">The name of the parameter.</param>
    /// <param name="prior">The distribution. Its inputs can depend on parameters that are already declared.</param>
    /// <param name="dimension">The elements, or null for one value.</param>
    /// <returns>The values, on the scale of the prior.</returns>
    /// <remarks>
    /// The sampler moves along the whole real line. The model therefore chooses a coordinate from the values that the
    /// prior allows, and adds the change of variables to the density. The coordinate is the value itself for any real
    /// number, the logarithm for a positive number and the log odds of the fraction along a bounded interval.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or an input of the prior does not fit. It can belong to another model, have the wrong
    /// length or another group dimension, or have the same element names in another order.
    /// </exception>
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension = null) =>
        DeclarePrior(name, prior, dimension, null);

    private Expr DeclarePrior(string name, RealDistribution prior, Dimension? dimension, DesignSchema? schema)
    {
        ArgumentNullException.ThrowIfNull(prior);
        prior.Validate(_owner, dimension?.Length ?? 1, nameof(prior), dimension);
        var coordinates = Declare(name, dimension, prior.Support, schema);
        var values = prior.Support.Values(coordinates);
        var (target, density) = prior.PriorTerms(coordinates, values);
        _priors.Add(new(density, prior));
        AddFactor(target);
        return values;
    }

    /// <summary>Declares one coefficient for each column of a design, with any continuous prior.</summary>
    /// <param name="name">The name of the coefficients.</param>
    /// <param name="schema">The design. The coefficients have the order of its columns.</param>
    /// <param name="prior">
    /// The distribution. Each input is one value for all coefficients or one for each. Inputs pair with the columns by
    /// position, even if they have names. A positive distribution, such as <see cref="LogNormal"/>, makes every
    /// coefficient positive, and this includes the intercept.
    /// </param>
    /// <returns>The coefficients, on the scale of the prior.</returns>
    /// <exception cref="ArgumentException">The name is blank or in use, or an input of the prior does not fit.</exception>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, RealDistribution prior)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var values = DeclarePrior(name, prior, new Dimension("coefficient", schema.ColumnCount), schema);
        return new CoefficientExpr(schema, values);
    }

    /// <summary>Copies observations and adds their independent log likelihoods, with every constant.</summary>
    /// <remarks>
    /// Each value must be one that the distribution can give. A <see cref="HalfNormal"/> value is 0 or more, a
    /// <see cref="LogNormal"/> value is more than 0, and a <see cref="Beta"/> value is more than 0 and less than 1.
    /// A <see cref="Uniform"/> value can equal either bound.
    /// </remarks>
    /// <exception cref="ArgumentException">A value is not finite, or the distribution cannot give it.</exception>
    public void Observe(string name, RealDistribution distribution, ReadOnlySpan<double> observed)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        distribution.Validate(_owner, observed.Length, nameof(distribution));
        var data = Expr.Constant(observed, nameof(observed));
        distribution.CheckObserved(data.Data!, nameof(observed));
        var terms = distribution.ObservedTerms(data);
        Reserve(name);
        _outcomes.Add(new(name, observed.Length, distribution.Mean, Distribution: distribution));
        _observations.Add(new(name, distribution.Name, LikelihoodKind.Density, terms, data.Data!, null,
            Continuous: distribution));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Converts observations of any number type to doubles and adds their independent log likelihoods.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// A value is missing, not finite or out of range for a double, or the distribution cannot give it.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe<T>(string name, RealDistribution distribution, ReadOnlySpan<T> observed)
        where T : struct, INumberBase<T> =>
        Observe(name, distribution, NumericValues.ToDoubles(observed, nameof(observed)));

    /// <summary>Copies counts of successes and adds their independent log likelihoods, with every constant.</summary>
    /// <remarks>
    /// One count is one observation whatever its number of trials. The same <paramref name="counts"/> with another
    /// distribution, or in a binomial regression, give a model that <see cref="ModelComparison"/> can compare with this
    /// one. A <see cref="Binomial"/> of the logit of a logistic regression gives the same density as the overload
    /// that takes a <see cref="RegressionSpec"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">A count or its number of trials is missing.</exception>
    public void Observe(string name, SuccessDistribution distribution, BinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(counts);
        distribution.Validate(_owner, counts.Count, nameof(distribution));
        CheckComplete(counts);
        AddSuccesses(name, distribution, counts);
    }

    /// <summary>Adds one log probability per row of category counts, including all constants.</summary>
    /// <remarks>
    /// The shapes follow the category order of <paramref name="counts"/>. A row without trials adds zero.
    /// Predictions put the counts of each row together in the same order as <see cref="MultinomialResponse.Counts"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or the shapes do not match the model, the rows or the number of categories.
    /// </exception>
    public void Observe(string name, DirichletMultinomial distribution, MultinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(counts);
        if (distribution.Inputs.Length != counts.CategoryCount)
        {
            throw new ArgumentException("Supply one shape per category.", nameof(distribution));
        }

        distribution.Validate(_owner, counts.Count, nameof(distribution));
        var terms = distribution.LogTerms(counts);
        var trials = counts.Trials.ToArray();
        CategoryOutcome(name, distribution, trials);
        AddProbabilities(name, nameof(DirichletMultinomial), terms, counts.Counts, trials);
    }

    /// <summary>
    /// Copies counts with no known upper limit and adds their independent log likelihoods, with every constant.
    /// </summary>
    /// <remarks>
    /// The same <paramref name="counts"/> with another distribution, or in a Poisson regression, give a model that
    /// <see cref="ModelComparison"/> can compare with this one. A <see cref="Poisson"/> of the log mean of a
    /// Poisson regression gives the same density as the overload that takes a <see cref="RegressionSpec"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">A count is missing.</exception>
    public void Observe(string name, CountDistribution distribution, PoissonResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(counts);
        distribution.Validate(_owner, counts.Count, nameof(distribution));
        var missing = counts.Missing.IndexOf(true);
        if (missing >= 0)
        {
            throw new ArgumentException($"Missing count at row {missing}.", nameof(counts));
        }

        AddCounts(name, distribution, counts);
    }

    /// <summary>Copies exact counts and inclusive ranges and adds one log probability per row.</summary>
    /// <remarks>
    /// For a Poisson range, the probability is the sum over all counts from the lower through the upper limit.
    /// A <see cref="NegativeBinomial"/> requires exact counts.
    /// Predictions describe the count before reporting. Use <see cref="CountRange.Contains"/> to apply a reporting
    /// rule to simulated counts. Models compared with <see cref="ModelComparison"/> must have the same limits.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are no rows.</exception>
    /// <exception cref="ArgumentException">
    /// The name is invalid or in use, the distribution does not fit the rows or model,
    /// or a negative binomial count has different lower and upper limits.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, CountDistribution distribution, ReadOnlySpan<CountRange> counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfZero(counts.Length, nameof(counts));
        distribution.Validate(_owner, counts.Length, nameof(distribution));
        var lower = new int[counts.Length];
        var upper = new int[counts.Length];
        for (var i = 0; i < counts.Length; i++)
        {
            lower[i] = counts[i].Lower;
            upper[i] = counts[i].Upper;
        }

        // All singletons have the same graph and scoring target as ordinary counts.
        AddCounts(name, distribution, Response.Poisson(lower), lower.AsSpan().SequenceEqual(upper) ? null : upper);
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

    private void AddSuccesses(string name, SuccessDistribution distribution, BinomialResponse counts)
    {
        var terms = distribution.LogTerms(counts);
        SuccessOutcome(name, distribution, counts.Trials, useDrawStream: false);
        AddProbabilities(name, distribution.Name, terms, counts.Successes, counts.Trials.ToArray());
    }

    private void AddCounts(string name, CountDistribution distribution, PoissonResponse counts, int[]? upper = null)
    {
        var terms = distribution.LogTerms(counts, upper);
        CountOutcome(name, distribution, counts.Count, useDrawStream: false);
        AddProbabilities(name, distribution.Name, terms, counts.Counts, null, upper);
    }

    private void AddProbabilities(string name, string distribution, Expr terms, ReadOnlySpan<int> counts, int[]? trials,
        int[]? upper = null)
    {
        var data = Array.ConvertAll(counts.ToArray(), x => (double)x);
        _observations.Add(new(name, distribution, LikelihoodKind.Probability, terms, data, trials, UpperCounts: upper));
        AddFactor(Functions.Sum(terms));
    }

    private void ObserveCounts(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? additionalPredictor,
        ReadOnlySpan<GroupEffect> varying)
    {
        if (spec.Response is not (BinomialResponse or PoissonResponse))
        {
            throw new ArgumentException("Expected a binomial or Poisson response.", nameof(spec));
        }

        Functions.CheckMissing(spec.Missing, nameof(spec));

        var mean = spec.Mean(spec.Design, coefficients, spec.Offset, additionalPredictor, varying, training: true);
        if (spec.Response is PoissonResponse events)
        {
            AddCounts(name, new Poisson(mean), events);
            return;
        }

        AddSuccesses(name, new Binomial(mean), (BinomialResponse)spec.Response);
    }

    /// <summary>Adds the likelihood of a regression, with every constant.</summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="spec">The design, response, link and offset.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="standardDeviation">
    /// The standard deviation of Gaussian observations, common to all rows or with one value per row. Omit it for counts.
    /// </param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">
    /// One group effect for each varying block of the specification, in the same order. Omit it if there are no blocks.
    /// </param>
    /// <exception cref="ArgumentNullException">Gaussian observations have no standard deviation.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a value is missing, or an argument does not fit the specification or this model.
    /// </exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? standardDeviation = null,
        Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Values.Owner != _owner)
        {
            throw new ArgumentException("Use coefficients from this model.", nameof(coefficients));
        }

        GroupEffect[] effects = [.. varying ?? []];
        if (spec.Response is not GaussianResponse response)
        {
            if (standardDeviation is not null)
            {
                throw new ArgumentException("Only Gaussian observations use a standard deviation.", nameof(standardDeviation));
            }

            ObserveCounts(name, spec, coefficients, additionalPredictor, effects);
            return;
        }

        Functions.CheckMissing(spec.Missing, nameof(spec));

        CheckScale(standardDeviation);
        var mean = spec.Mean(spec.Design, coefficients, spec.Offset, additionalPredictor, effects, training: true);

        Observe(name, RegressionResponse(mean, standardDeviation, response.Count), response.Values);
    }

    private static void CheckScale([NotNull] Expr? standardDeviation)
    {
        if (standardDeviation is null)
        {
            throw new ArgumentNullException(nameof(standardDeviation), "Supply a standard deviation for a Gaussian response.");
        }

        DistributionInputs.CheckPositive(standardDeviation, nameof(standardDeviation));
    }

    // Checks both inputs of a Gaussian regression here, so that an error names what the caller passed. The mean and the
    // sign of the scale are checked already.
    private Normal RegressionResponse(Expr mean, Expr standardDeviation, int rows)
    {
        DistributionInputs.Validate(_owner, rows, null, nameof(standardDeviation), (nameof(mean), mean),
            (nameof(standardDeviation), standardDeviation));
        return new Normal(mean, standardDeviation);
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
    /// <returns>
    /// The same values. If the dimension has element names, the result carries them, so a prior can check their order.
    /// The expression that you passed keeps only the names that it had.
    /// </returns>
    /// <remarks>
    /// If the dimension has element names, a parameter or a named calculation in the expression cannot have the same
    /// names in another order. Group keys count as names. To change the order, use <see cref="Functions.Gather"/>.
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

        if (dimension?.ElementNames is not null && new ElementOrders(value).Reorders(dimension))
        {
            throw new ArgumentException("A parameter or a calculation in the expression has the same element names in another order. " +
                "Use the same order, or change the order of the values with Functions.Gather.", nameof(dimension));
        }

        var names = dimension?.ElementNames is null ? null : dimension;
        dimension = Dimension.ForRecord(dimension ?? value.GroupDimension, value.Dimension);
        Reserve(name);
        _outputs.Add(new NamedOutput(name, value, dimension));
        return names is null ? value : value.WithNames(names);
    }

    /// <summary>Compiles the current graph and draws a named posterior on the declared parameter scales.</summary>
    /// <exception cref="InvalidOperationException">The graph cannot compile or the density leaves an element of a
    /// <see cref="FreeParameter"/> unused in direct gathers.</exception>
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

        // A custom factor prevents prior simulation, but we still know which vectors have no declared prior.
        List<ModelParameter>? freeVectors = null;
        for (var i = 0; i < _parameters.Count; i++)
        {
            if (_priors[i] == default && _parameters[i].Length > 1)
            {
                (freeVectors ??= []).Add(_parameters[i]);
            }
        }

        return new CompiledModel(_target, _count, [.. _parameters], [.. _outputs],
            _hasCustomDensity ? null : [.. _priors], [.. _outcomes], [.. _observations], _densityId, freeVectors);
    }

    private Expr Declare(string name, Dimension? dimension, Support support, DesignSchema? schema = null,
        Support[]? columnSupports = null)
    {
        var length = dimension?.Length ?? 1;
        var next = checked(_count + length);
        Reserve(name);
        dimension = Dimension.ForOtherValues(dimension);
        var node = new Expr(Operation.Parameter, length, owner: _owner, offset: _count, dimension: dimension);
        _parameters.Add(new ModelParameter(name, _count, length, dimension, support.Transform, schema)
        {
            Bounds = support.Bounds,
            ColumnSupports = columnSupports,
        });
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

/// <summary>How to score and draw a block. A flat prior has no entries.</summary>
internal readonly record struct ParameterPrior(Expr? Density, RealDistribution? Distribution = null,
    double[]? PartialShapes = null, string? CorrelationName = null, RealDistribution[]? Columns = null);

internal sealed record NamedOutput(string Name, Expr Expression, Dimension? Dimension)
{
    /// <summary>Gets the local design column that a group effect multiplies, or null for any other output.</summary>
    internal DesignColumn? EffectColumn { get; init; }

    /// <summary>Gets whether this is a latent curve, or the coefficients of an approximate one. A calculation can share
    /// the dimension of a curve and is neither.</summary>
    internal bool IsCurve { get; init; }
}
