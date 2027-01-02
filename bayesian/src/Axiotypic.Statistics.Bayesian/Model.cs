// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Declares the parameters, priors and observations of a Bayesian model.</summary>
/// <remarks>
/// A prior describes plausible parameter values before seeing the data. The likelihood measures how well each
/// choice of values explains the observations. To obtain the posterior density, multiply the prior density
/// by the likelihood and divide by the integral of that product over all parameter values.
/// The integral must be positive and finite. This division makes the total probability one.
/// <see cref="Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/> generates approximate posterior draws.
/// <para>
/// A declaration builds a calculation. For example, <see cref="Parameter(string, RealDistribution, Dimension?)"/>
/// returns an <see cref="Expr"/> that stands for the unknown value. Read its draws by name from the resulting
/// <see cref="Posterior"/>. Use <see cref="Deterministic"/> to save a calculation on the same draws, or
/// <see cref="Calculate"/> to add one after the fit.
/// </para>
/// </remarks>
/// <example>
/// Estimate the chance of a hit from six hits in nine independent trials with the same chance p.
/// Starting with Beta(1, 1), add six hits to the first shape and three misses to the second.
/// The posterior is Beta(7, 4), so the sampled mean should be near 7/11.
/// <code language="csharp">
/// using Axiotypic.Statistics.Bayesian;
/// using Axiotypic.Statistics.Modeling;
/// var model = new Model();
/// var p = model.Parameter("p", new Beta(1, 1));
/// model.Observe("hits", new Binomial(p), Response.Binomial([6], 9));
/// var fit = model.Sample(new NutsOptions(42));
/// System.Console.WriteLine(fit.CheckSampling());
/// System.Console.WriteLine(fit["p"].Summary().Mean);
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
/// open Axiotypic.Statistics.Modeling
///
/// let model = Model()
/// let p = model.Parameter("p", Beta(1., 1.))
/// model.Observe("hits", Binomial(p), Response.Binomial(ReadOnlySpan [| 6 |], 9))
/// let fit = model.Sample(NutsOptions 42UL)
/// printfn "%O" (fit.CheckSampling())
/// printfn "%g" (fit["p"].Summary().Mean)
/// </code>
/// </example>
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
    /// cannot prove that the posterior is proper. With a flat prior on the real line, check that the likelihood
    /// has a finite, positive integral so that the posterior can be scaled to have total probability one.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The name is blank or in use.</exception>
    public Expr FreeParameter(string name, Dimension? dimension = null)
    {
        var parameter = Declare(name, dimension, Support.Real);
        _priors.Add(default);
        return parameter;
    }

    /// <summary>Declares one parameter or a vector of parameters with a continuous prior.</summary>
    /// <param name="name">The name of the parameter.</param>
    /// <param name="prior">The distribution. Its inputs can depend on parameters that are already declared.</param>
    /// <param name="dimension">The elements, or null for one value.</param>
    /// <returns>The values, on the scale of the prior.</returns>
    /// <remarks>
    /// The prior treats the elements as independent given its inputs. They can still vary together across
    /// prior draws if they share an uncertain input, such as a mean.
    /// <para>
    /// The sampler moves along the whole real line. The model therefore chooses a coordinate from the values that the
    /// prior allows, and adds the change of variables to the density. An unrestricted value is its own coordinate.
    /// With only a lower bound, the coordinate is the logarithm of the distance above it. With only an upper bound,
    /// it is minus the logarithm of the distance below it. With both bounds, it is the log odds of the fraction
    /// along the interval.
    /// For example, a beta prior gives the sampler the coordinate ln(p / (1 − p)), but the expression and the
    /// saved draws both give p.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or an input of the prior does not fit. It can belong to another model, have the wrong
    /// length or another group dimension, or have the same element names in another order.
    /// </exception>
#pragma warning disable RS0027 // The overload with coordinates requires all four arguments, so no existing call can select it.
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension = null) =>
#pragma warning restore RS0027
        DeclarePrior(name, prior, dimension, null);

    /// <summary>Declares one value per group, independent of the others given the prior inputs.</summary>
    /// <param name="name">The name of the parameter.</param>
    /// <param name="prior">The distribution. Each input is one value for all groups or one for each.</param>
    /// <param name="groups">The grouping. Its keys give the order of the values and their names in a summary.</param>
    /// <returns>The values, on the scale of the prior. Index them with the grouping to get one value per row.</returns>
    /// <remarks>
    /// This is <see cref="Parameter(string, RealDistribution, Dimension?)"/> with <see cref="Dimension.ForGroups"/>.
    /// A declared group without rows has a value too.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The prior or the grouping is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or in use, or an input of the prior does not fit.</exception>
    public Expr ParameterBy(string name, RealDistribution prior, GroupIndex groups) =>
        Parameter(name, prior, Dimension.ForGroups(groups));

    private Expr DeclarePrior(string name, RealDistribution prior, Dimension? dimension, DesignSchema? schema)
    {
        ArgumentNullException.ThrowIfNull(prior);
        prior.Validate(_owner, dimension?.Length ?? 1, nameof(prior), dimension);
        var supports = (prior as Truncated)?.ElementSupports;
        var coordinates = Declare(name, dimension, prior.Support, schema, supports);
        var values = supports is null ? prior.Support.Values(coordinates) : FittedColumns(coordinates, supports);
        var (target, density) = prior.PriorTerms(coordinates, values);
        _priors.Add(new(density, prior));
        AddPrior(target);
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

    /// <summary>Declares the coefficients of a design from priors for the probabilities at a few profiles.</summary>
    /// <remarks>
    /// The coefficients are the parameters of the model, and their joint prior includes the change of variables from the
    /// probabilities. Observations keep their own whole counts. The prior does not add rows to them.
    /// </remarks>
    /// <param name="name">The name of the coefficients.</param>
    /// <param name="prior">The joint prior. Its anchors supply the schema of the design.</param>
    /// <returns>The coefficients, in the order of the design columns.</returns>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or in use.</exception>
    public CoefficientExpr Coefficients(string name, InducedPrior prior)
    {
        ArgumentNullException.ThrowIfNull(prior);
        var schema = prior.ProbabilityPrior.Anchors.Schema;
        var values = Declare(name, new Dimension("coefficient", schema.ColumnCount), Support.Real, schema);
        var density = prior.LogDensity(values);
        _priors.Add(new(density, Induced: prior));
        AddPrior(density);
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
        var data = distribution.Observations(observed, _owner, nameof(distribution));
        var terms = distribution.ObservedTerms(data);
        AddMeasurements(name, distribution, terms, data.Data!, null);
    }

    /// <summary>Copies continuous observations and adds a log density for each exact value and a log probability for each range.</summary>
    /// <remarks>
    /// Simulations and expected responses describe the measurement before censoring. Use <see cref="ValueRange.Contains"/>
    /// to check whether a simulated value would have fallen in a reported range. Comparisons require the same reports.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentException">The name is invalid or in use, or the reports are empty, impossible or unsupported.</exception>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, RealDistribution distribution, ReadOnlySpan<ValueRange> observed)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        var (terms, data, ranges) = distribution.Reports(observed, _owner, nameof(distribution));
        AddMeasurements(name, distribution, terms, data, ranges);
    }

    private void AddMeasurements(string name, RealDistribution distribution, Expr terms, double[] data, ValueRange[]? ranges)
    {
        var kind = ranges is null ? LikelihoodKind.Density : LikelihoodKind.Censored;
        var mean = distribution.Mean;
        Reserve(name);
        _outcomes.Add(new(name, data.Length, mean, Distribution: distribution));
        _observations.Add(new(name, distribution.Name, kind, terms, data, null, Continuous: distribution, Ranges: ranges));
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

    /// <summary>Adds one log probability or log density per observation to the target and to pointwise scores.</summary>
    /// <param name="name">The response name for scoring and comparison.</param>
    /// <param name="logLikelihoods">One term per row in order, including all normalizing constants.</param>
    /// <param name="kind">
    /// What each term measures. A log probability cannot be above zero. A log density can be positive.
    /// </param>
    /// <param name="observed">The finite responses in row order. The model copies them for comparison.</param>
    /// <param name="trials">For successes in known trials, the number of trials per row. The model copies them.</param>
    /// <remarks>
    /// The caller supplies the complete expression, including its dependence on the data. Each row is one scoring
    /// unit. Prior sampling remains available. Simulation and expected responses require a distribution and will
    /// throw <see cref="InvalidOperationException"/> naming this response. See <see cref="CustomDistribution"/> and
    /// <see cref="CustomCountDistribution"/>.
    /// <para>
    /// The model checks every log probability wherever it calculates one, such as in a fit, an update or a score. A term
    /// above zero by more than 1e-6 stops the calculation with an <see cref="ArithmeticException"/> that names the
    /// response and the row, even if the total is negative. During a fit it can arrive inside an
    /// <see cref="AggregateException"/>. The model keeps a smaller excess as it is, because rounding can cause it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The name, kind, expression, responses or trial counts are invalid, or the terms depend on no parameter and one of
    /// them is a log probability above zero. The model then stays as it was.
    /// </exception>
    public void ObserveLogLikelihoods(string name, Expr logLikelihoods, LikelihoodKind kind, ReadOnlySpan<double> observed,
        ReadOnlySpan<int> trials = default)
    {
        ArgumentNullException.ThrowIfNull(logLikelihoods);
        if (logLikelihoods.Owner is not null && logLikelihoods.Owner != _owner || logLikelihoods.Length != observed.Length)
        {
            throw new ArgumentException("Supply one log likelihood from this model for each observation.", nameof(logLikelihoods));
        }

        PointwiseLogLikelihood.CheckObservations(kind, observed, trials);
        var terms = kind == LikelihoodKind.Probability
            ? LogProbabilityCheck.Apply(name, logLikelihoods, nameof(logLikelihoods)) : logLikelihoods;
        var factor = new ObservedFactor(name, "Custom", kind, terms, observed.ToArray(),
            trials.IsEmpty ? null : trials.ToArray())
        {
            ScoresOnly = true,
        };
        Reserve(name);
        _observations.Add(factor);
        _outcomes.Add(new(name, observed.Length, null, ScoresOnly: true));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Copies counts of successes and adds their independent log likelihoods, with every constant.</summary>
    /// <remarks>
    /// One count is one observation whatever its number of trials. The same <paramref name="counts"/> with another
    /// distribution, or in a binomial regression, give a model that <see cref="ModelComparison"/> can compare with this
    /// one. For a logistic regression with linear predictor <c>eta</c>, pass
    /// <c>new Binomial(Functions.Logistic(eta))</c>. The constructor expects a probability between zero and one.
    /// </remarks>
    /// <exception cref="ArgumentException">A count or its number of trials is missing.</exception>
    public void Observe(string name, SuccessDistribution distribution, BinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        distribution.ValidateCounts(counts, _owner, nameof(distribution));
        AddSuccesses(name, distribution, counts);
    }

    /// <summary>Adds one joint multinomial log probability per row, including all constants.</summary>
    /// <remarks>Counts follow the order of the probabilities. A row without trials contributes zero.</remarks>
    /// <exception cref="ArgumentNullException">The distribution or counts are null.</exception>
    /// <exception cref="ArgumentException">The name is blank or in use, or the probabilities do not fit the model or counts.</exception>
    public void Observe(string name, Multinomial distribution, MultinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        var terms = distribution.LogProbabilities(counts, _owner, nameof(distribution));
        var trials = counts.Trials.ToArray();
        MultinomialOutcome(name, distribution, trials);
        AddProbabilities(name, nameof(Multinomial), terms, counts.Counts, trials);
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
        var terms = distribution.LogProbabilities(counts, _owner, nameof(distribution));
        var trials = counts.Trials.ToArray();
        CategoryOutcome(name, distribution, trials);
        AddProbabilities(name, nameof(DirichletMultinomial), terms, counts.Counts, trials);
    }

    /// <summary>
    /// Copies counts with no known upper limit and adds their independent log likelihoods, with every constant.
    /// </summary>
    /// <remarks>
    /// The same <paramref name="counts"/> with another distribution, or in a Poisson regression, give a model that
    /// <see cref="ModelComparison"/> can compare with this one. For a Poisson regression with log mean <c>eta</c>,
    /// pass <c>new Poisson(Functions.Exp(eta))</c>. The constructor expects the mean count.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A count is missing, the name is invalid or in use, or the distribution does not fit the rows or model. A
    /// <see cref="CustomCountDistribution"/> does not fit if its formula gives another number of terms, uses a parameter
    /// that no input depends on, or gives a log probability above zero without a parameter.
    /// </exception>
    public void Observe(string name, CountDistribution distribution, PoissonResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        distribution.ValidateCounts(counts, _owner, nameof(distribution));
        AddCounts(name, distribution, counts, null, nameof(distribution));
    }

    /// <summary>
    /// Copies exact counts with no known upper limit and adds their independent log likelihoods, with every constant.
    /// </summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="distribution">
    /// The likelihood, such as <see cref="Poisson"/>, <see cref="NegativeBinomial"/> or a
    /// <see cref="CustomCountDistribution"/>. Its inputs have one value for all rows or one per row.
    /// </param>
    /// <param name="counts">One count per row, each zero or more. Later changes to the array do not reach the model.</param>
    /// <remarks>
    /// This gives the same model as <see cref="Observe(string, CountDistribution, PoissonResponse)"/> with
    /// <c>Response.Poisson(counts)</c>. Only <paramref name="distribution"/> chooses the likelihood. Use the other method if
    /// you already have a <see cref="PoissonResponse"/>, for example from a data frame.
    /// <para>
    /// If each row counts successes in a known number of trials, such as 6 correct answers to 9 questions, a count cannot
    /// exceed its trials. Pass <c>Response.Binomial(successes, trials)</c> and a <see cref="SuccessDistribution"/> to
    /// <see cref="Observe(string, SuccessDistribution, BinomialResponse)"/> instead. For counts reported as ranges, use
    /// <see cref="Observe(string, CountDistribution, ReadOnlySpan{CountRange})"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// These counts vary more than a Poisson distribution allows, so the model uses a negative binomial.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// var mean = model.Parameter("mean", new Gamma(shape: 2, rate: 1));
    /// var precision = model.Parameter("precision", new Exponential(rate: 0.5));
    /// model.ObserveCounts("events", new NegativeBinomial(mean, precision), [3, 0, 10, 0, 5, 1, 2, 6]);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// let counts = [| 3; 0; 10; 0; 5; 1; 2; 6 |]
    /// let model = Model()
    /// let mean = model.Parameter("mean", Gamma(shape = 2., rate = 1.))
    /// let precision = model.Parameter("precision", Exponential(rate = 0.5))
    /// model.ObserveCounts("events", NegativeBinomial(mean, precision), counts)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are no counts.</exception>
    /// <exception cref="ArgumentException">
    /// A count is negative, the name is invalid or in use, or the distribution does not fit the rows or model. A
    /// <see cref="CustomCountDistribution"/> does not fit if its formula gives another number of terms, uses a parameter
    /// that no input depends on, or gives a log probability above zero without a parameter.
    /// </exception>
    public void ObserveCounts(string name, CountDistribution distribution, ReadOnlySpan<int> counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        Observe(name, distribution, Response.Poisson(counts));
    }

    /// <summary>Copies exact counts and inclusive ranges and adds one log probability per row.</summary>
    /// <remarks>
    /// For <see cref="Poisson"/> and <see cref="NegativeBinomial"/>, the probability is the sum over all counts
    /// from the lower through the upper limit. A <see cref="CustomCountDistribution"/> supports only rows whose two
    /// limits are equal.
    /// Predictions describe the count before reporting. Use <see cref="CountRange.Contains"/> to apply a reporting
    /// rule to simulated counts. Models compared with <see cref="ModelComparison"/> must have the same limits.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are no rows.</exception>
    /// <exception cref="ArgumentException">
    /// The name is invalid or in use, or the distribution does not fit the rows or model or does not support a range.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, CountDistribution distribution, ReadOnlySpan<CountRange> counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        var (lower, upper) = distribution.Limits(counts, _owner, nameof(distribution));
        AddCounts(name, distribution, lower, upper, nameof(distribution));
    }

    /// <summary>Copies ordered answers and adds one log probability per row.</summary>
    /// <remarks>
    /// The answers and the thresholds must have the same labels in the same order. A score or a predictive check reads each
    /// answer as its position in that list.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution or the answers are null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, the labels differ, or the distribution does not fit the rows or this model.
    /// </exception>
    public void Observe(string name, OrderedLogistic distribution, OrderedAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        distribution.Validate(_owner, answers, nameof(answers), nameof(distribution));
        AddAnswers(name, distribution, answers.Positions);
    }

    // A refit has only the positions, which it read from the score of the full fit.
    internal void ObservePositions(string name, OrderedLogistic distribution, ReadOnlySpan<int> positions, string parameter)
    {
        distribution.Validate(_owner, positions.Length, parameter);
        AddAnswers(name, distribution, positions);
    }

    private void AddAnswers(string name, OrderedLogistic distribution, ReadOnlySpan<int> positions)
    {
        var terms = distribution.LogTerms(positions);
        AnswerOutcome(name, distribution, positions.Length);
        AddProbabilities(name, OrderedLogistic.Name, terms, positions, null, answers: distribution.Thresholds.LabelArray);
    }

    private void AddSuccesses(string name, SuccessDistribution distribution, BinomialResponse counts)
    {
        var terms = distribution.LogTerms(counts);
        SuccessOutcome(name, distribution, counts.Trials, useDrawStream: false);
        AddProbabilities(name, distribution.Name, terms, counts.Successes, counts.Trials.ToArray());
    }

    private void AddCounts(string name, CountDistribution distribution, PoissonResponse counts, int[]? upper = null,
        string? parameter = null)
    {
        var terms = distribution.CheckedTerms(name, counts, upper, parameter);
        CountOutcome(name, distribution, counts.Count, useDrawStream: false);
        AddProbabilities(name, distribution.Name, terms, counts.Counts, null, upper);
    }

    private void AddProbabilities(string name, string distribution, Expr terms, ReadOnlySpan<int> counts, int[]? trials,
        int[]? upper = null, string[]? answers = null)
    {
        var data = Array.ConvertAll(counts.ToArray(), x => (double)x);
        _observations.Add(new(name, distribution, LikelihoodKind.Probability, terms, data, trials, UpperCounts: upper)
        {
            Answers = answers,
        });
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Adds the likelihood of a regression, with every constant.</summary>
    /// <remarks>
    /// For a Gaussian response, the standard deviation measures the spread of observations
    /// around their predicted means. For binomial data the model converts log odds to a
    /// probability for each trial. For Poisson data it exponentiates the linear predictor to get
    /// the expected count. Each linear predictor already includes the specification's offset.
    /// </remarks>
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

        if (spec.Response is not GaussianResponse && standardDeviation is not null)
        {
            throw new ArgumentException("Only Gaussian observations use a standard deviation.", nameof(standardDeviation));
        }

        Functions.CheckMissing(spec.Missing, nameof(spec));
        if (spec.Response is GaussianResponse)
        {
            CheckScale(standardDeviation);
        }

        GroupEffect[] effects = [.. varying ?? []];
        var predictor = spec.BuildLinearPredictor(spec.Design, coefficients, spec.Offset, additionalPredictor, effects, training: true);
        var mean = spec.InverseLink(predictor.Total);
        switch (spec.Response)
        {
            case GaussianResponse values:
                Observe(name, RegressionResponse(mean, standardDeviation!, values.Count), values.Values);
                break;
            case PoissonResponse events:
                AddCounts(name, new Poisson(mean), events);
                break;
            case BinomialResponse successes:
                AddSuccesses(name, new Binomial(mean), successes);
                break;
            default:
                throw new ArgumentException("Expected a Gaussian, binomial or Poisson response.", nameof(spec));
        }

        _outcomes[^1] = _outcomes[^1] with { Offset = spec.Offset };
        _observations[^1] = _observations[^1] with
        {
            Regression = new(spec, coefficients, effects, standardDeviation, additionalPredictor, predictor),
        };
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
    /// <remarks>
    /// Adding a term to the log density multiplies the density by the exponential of that term. The model cannot
    /// tell whether the factor represents a prior or data, so it disables <see cref="SamplePrior"/>. To score
    /// observations separately or draw from the prior, use <see cref="ObserveLogLikelihoods"/> for data.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The factor is null.</exception>
    /// <exception cref="ArgumentException">The factor has more than one element or belongs to another model.</exception>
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
        var record = CheckCalculation(_owner, value, dimension);
        var names = dimension?.ElementNames is null ? null : dimension;
        Reserve(name);
        _outputs.Add(new NamedOutput(name, value, record));
        return names is null ? value : value.WithNames(names);
    }

    /// <summary>Fits the model with the No-U-Turn Sampler (NUTS) and returns draws on the declared scales.</summary>
    /// <remarks>
    /// NUTS follows the slope of the log density to explore plausible combinations of
    /// parameters. A chain keeps one position per step after warm-up. Each position gives
    /// one value for every scalar parameter. Values from the same step belong together, so
    /// use them together when calculating a quantity such as a ratio.
    /// </remarks>
    /// <param name="options">The seed, number of chains and settings for each chain.</param>
    /// <param name="initialPositions">
    /// One starting vector per chain, copied in unconstrained coordinate order, or null for random starts.
    /// For example, start a probability at 0.5 by supplying its log odds, zero. To give the probability itself, use
    /// <see cref="Sample(NutsOptions, ReadOnlySpan{IReadOnlyDictionary{string, double[]}}, CancellationToken)"/>.
    /// </param>
    /// <param name="cancellationToken">Cancels the fit without returning partial chains.</param>
    /// <returns>One joint draw of the parameters and named calculations per retained step of each chain.</returns>
    /// <exception cref="ArgumentException">
    /// The settings or starting points are invalid, or a chain finds no valid start.
    /// </exception>
    /// <exception cref="ArithmeticException">A named calculation gives a nonfinite result on a retained draw.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    /// <exception cref="InvalidOperationException">The graph cannot compile or the density leaves an element of a
    /// <see cref="FreeParameter"/> unused in direct gathers.</exception>
    public Posterior Sample(NutsOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
        => Compile().Sample(options, initialPositions, cancellationToken);

    /// <summary>Fits the model with chains that start at values on the scales of the model.</summary>
    /// <remarks>
    /// Name only the parameters that need a start. The library converts each value to the scale of the sampler. It draws the
    /// other parameters at random, as <see cref="Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/> does. If the
    /// density is not finite at a start, the chain keeps your values and draws the others again, up to 100 times in all. A set
    /// that names every parameter gets one try.
    /// <para>
    /// R-hat compares chains that began apart. If you give every chain the same values, it is less able to show that they all
    /// missed a region. Give each chain its own values if you can.
    /// </para>
    /// <para>
    /// Give an array with one number for a single parameter. Give a vector in the order of its elements, coefficients in the
    /// order of the columns, and proportions as shares that add up to one. These are the scales and the order of the draws.
    /// </para>
    /// </remarks>
    /// <param name="options">The seed, number of chains and settings for each chain.</param>
    /// <param name="startingValues">
    /// One set of values for all chains, or one set per chain. A set pairs the names of parameters with their values.
    /// </param>
    /// <param name="cancellationToken">Cancels the fit without returning partial chains.</param>
    /// <returns>One joint draw of the parameters and named calculations per retained step of each chain.</returns>
    /// <example>
    /// Five groups of 60 people recalled a list after 0 to 14 days. Every chain starts with a recall of 0.85 on day 0 and a
    /// loss rate of 0.1 per day.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// double[] days = [0, 1, 3, 7, 14];
    /// var model = new Model();
    /// var start = model.Parameter("start", new Uniform(0, 1));
    /// var rate = model.Parameter("rate", new Exponential(1));
    /// model.Observe("recalled", new Binomial(start * Functions.Exp(-rate * days)), Response.Binomial([51, 44, 35, 22, 12], 60));
    /// var first = new Dictionary&lt;string, double[]&gt; { ["start"] = [0.85], ["rate"] = [0.1] };
    /// var fit = model.Sample(new NutsOptions(1), [first]);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let days = [| 0.; 1.; 3.; 7.; 14. |]
    /// let model = Model()
    /// let start = model.Parameter("start", Uniform(0., 1.))
    /// let rate = model.Parameter("rate", Exponential 1.)
    /// let recall = start * Functions.Exp(-rate * days)
    /// model.Observe("recalled", Binomial recall, Response.Binomial([| 51; 44; 35; 22; 12 |], 60))
    /// let first = readOnlyDict [ "start", [| 0.85 |]; "rate", [| 0.1 |] ]
    /// let fit = model.Sample(NutsOptions 1UL, [| first |])
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    /// <exception cref="ArgumentException">
    /// The settings are invalid, or a chain finds no valid start. A set names something that is not a parameter, or gives a
    /// parameter the wrong number of values or a value outside its range. The number of sets is neither one nor the number of
    /// chains.
    /// </exception>
    /// <exception cref="ArithmeticException">A named calculation gives a nonfinite result on a retained draw.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    /// <exception cref="InvalidOperationException">The graph cannot compile or the density leaves an element of a
    /// <see cref="FreeParameter"/> unused in direct gathers.</exception>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // A null or an empty list by position keeps the meaning that it had before.
    public Posterior Sample(NutsOptions options, ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => Compile().Sample(options, startingValues, cancellationToken);

    /// <summary>Captures the current graph and parameter order for concurrent evaluation.</summary>
    /// <remarks>Later declarations affect only new compilations. Reuse the result to fit the same model again.</remarks>
    /// <exception cref="InvalidOperationException">
    /// The model has no parameters or no log density, or a declared parameter does not contribute to the density.
    /// </exception>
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

        CheckContributions(_target);
        return new CompiledModel(_target, _count, [.. _parameters], [.. _outputs],
            _hasCustomDensity ? null : [.. _priors], [.. _outcomes], [.. _observations], _densityId, freeVectors)
        {
            DeclaredPriors = [.. _priors],
            InputChecks = [.. _inputChecks],
            Owner = _owner,
        };
    }

    private Expr Declare(string name, Dimension? dimension, Support support, DesignSchema? schema = null,
        Support[]? columnSupports = null, GroupIndex? proportionGroups = null)
    {
        var length = support.Transform == ParameterTransform.StickBreaking
            ? dimension!.Length - (proportionGroups?.Count ?? 1) : dimension?.Length ?? 1;
        var next = checked(_count + length);
        Reserve(name);
        // ProportionsBy makes a dimension of its own, and only that one can have groups of categories.
        dimension = proportionGroups is null ? Dimension.ForOtherValues(dimension) : dimension;
        var node = new Expr(Operation.Parameter, length, owner: _owner, offset: _count,
            dimension: length == dimension?.Length ? dimension : null);
        _parameters.Add(new ModelParameter(name, _count, length, dimension, support.Transform, schema)
        {
            Bounds = support.Bounds,
            ColumnSupports = columnSupports,
            ProportionGroups = proportionGroups,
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
    double[]? PartialShapes = null, string? CorrelationName = null, RealDistribution[]? Columns = null,
    InducedPrior? Induced = null);

internal sealed record NamedOutput(string Name, Expr Expression, Dimension? Dimension)
{
    /// <summary>Gets the local design column that a group effect multiplies, or null for any other output.</summary>
    internal DesignColumn? EffectColumn { get; init; }

    /// <summary>Gets the design whose columns these coefficients multiply, in order, or null for any other output.</summary>
    internal DesignSchema? Schema { get; init; }

    /// <summary>Gets whether this is a latent curve, or the coefficients of an approximate one. A calculation can share
    /// the dimension of a curve and is neither.</summary>
    internal bool IsCurve { get; init; }

    /// <summary>Gets whether these are the thresholds between ordered answers. Their names hold the answers.</summary>
    internal bool IsThresholds { get; init; }

    /// <summary>Gets whether these are group effects that add up to zero. The parameter that gives them has no groups, so
    /// only the effects show the order of the groups in a file.</summary>
    internal bool IsZeroSum { get; init; }
}
