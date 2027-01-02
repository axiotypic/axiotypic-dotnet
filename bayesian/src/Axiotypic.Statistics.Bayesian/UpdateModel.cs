// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Additional observations and conditional priors evaluated against an immutable set of joint draws.</summary>
/// <remarks>
/// <para>
/// An update reuses the original draws. A draw that predicts the new data well gains
/// weight relative to one that predicts them poorly. Including an old observation again
/// would count its likelihood twice. If the new data favor a region that the original
/// draws barely covered, fit the combined data from scratch.
/// </para>
/// Use <see cref="Fitted"/> to read an existing quantity and <see cref="Retain"/> to include it in the result.
/// Declare only new evidence. For the next batch begin another update on the returned posterior.
/// <para>
/// After any observation or <see cref="AddLogLikelihood"/>, call <see cref="Update"/> before predicting.
/// Use its result or draws derived from it in memory, including after reweighting, resampling, moves or
/// later updates. Predictions use the supplied rows and weights. Adding outcomes or calculations preserves
/// eligibility if the draws still contain the inputs they need.
/// </para>
/// <para>
/// To predict before applying evidence or after loading draws, begin a separate batch on those draws
/// and declare outcomes without observations. A new parameter still needs draws from this batch.
/// </para>
/// </remarks>
public sealed partial class UpdateModel
{
    private readonly ParameterDraws _source;
    private readonly Model _graph = new();
    private readonly Dictionary<string, (Expr Value, int Offset)> _inputs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _retained = new(StringComparer.Ordinal);
    private readonly List<Expr> _increments = [];

    internal UpdateModel(ParameterDraws source)
    {
        _source = source;
        _graph.ReserveInputs(source);
    }

    /// <summary>Reads an existing variable on its declared scale in the current joint draw.</summary>
    /// <remarks>
    /// Reading a variable lets it contribute to the new calculation. Call <see cref="Retain"/>
    /// if you also need that variable in the returned draws, for example for a later update.
    /// </remarks>
    public Expr Fitted(string name)
    {
        if (!_inputs.TryGetValue(name, out var input))
        {
            var variable = _source[name];
            var node = _graph.UpdateInput(variable.CoordinateCount, variable.IsProportions ? null : variable.Dimension);
            // A unit interval value can round to 0 or 1. Start from its log odds, so that both logarithms stay finite.
            var value = variable.ColumnSupports is { } supports ? Model.FittedColumns(node, supports)
                : variable.IsProportions ? StickBreaking.Values(node, variable.Dimension!)
                : variable.KeepsLogOdds ? Functions.Logistic(node) : node;
            input = (value, node.Offset);
            _inputs.Add(name, input);
        }

        return input.Value;
    }

    /// <summary>Reads and retains an existing variable, preserving its dimension and coefficient schema.</summary>
    public Expr Retain(string name)
    {
        var value = Fitted(name);
        _retained.Add(name);
        return value;
    }

    /// <summary>Includes every source variable in the result.</summary>
    public void RetainAll()
    {
        foreach (var variable in _source.Variables)
        {
            _retained.Add(variable.Name);
        }
    }

    /// <summary>Reads a coefficient block for use with observations encoded using the training schema.</summary>
    public CoefficientExpr FittedCoefficients(string name)
    {
        var schema = _source[name].Schema ?? throw new ArgumentException("Expected a fitted coefficient block.", nameof(name));
        return new CoefficientExpr(schema, Fitted(name));
    }

    /// <summary>Draws a new parameter from any continuous prior, conditional on the inputs of the prior.</summary>
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension = null) =>
        _graph.Parameter(name, prior, dimension);

    /// <summary>Draws one new value per group from any continuous prior, conditional on the inputs of the prior.</summary>
    /// <inheritdoc cref="Model.ParameterBy(string, RealDistribution, GroupIndex)" path="/param|/returns|/remarks|/exception"/>
    public Expr ParameterBy(string name, RealDistribution prior, GroupIndex groups) =>
        _graph.ParameterBy(name, prior, groups);

    /// <inheritdoc cref="Model.ProportionsBy"/>
    public GroupedProportions ProportionsBy(string name, Dirichlet prior, GroupIndex groups, Dimension? dimension = null) =>
        _graph.ProportionsBy(name, prior, groups, dimension);

    /// <inheritdoc cref="Model.Proportions"/>
    public Expr Proportions(string name, Dirichlet prior, Dimension? dimension = null) =>
        _graph.Proportions(name, prior, dimension);

    /// <summary>Draws a new coefficient for each column of a design from any continuous prior.</summary>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, RealDistribution prior) =>
        _graph.Coefficients(name, schema, prior);

    /// <summary>Draws new coefficients of a design from priors for the probabilities at a few profiles.</summary>
    /// <inheritdoc cref="Model.Coefficients(string, InducedPrior)" path="/param|/returns|/exception"/>
    public CoefficientExpr Coefficients(string name, InducedPrior prior) => _graph.Coefficients(name, prior);

    /// <inheritdoc cref="Model.CoefficientsByColumn"/>
    public CoefficientExpr CoefficientsByColumn(string name, DesignSchema schema,
        ReadOnlySpan<(DesignColumn Column, RealDistribution Prior)> priors, RealDistribution? defaultPrior = null) =>
        _graph.CoefficientsByColumn(name, schema, priors, defaultPrior);

    /// <summary>Records a derived quantity on the updated draws.</summary>
    public Expr Deterministic(string name, Expr value, Dimension? dimension = null) => _graph.Deterministic(name, value, dimension);

    /// <summary>Adds new observations with any continuous distribution.</summary>
    /// <exception cref="ArgumentException">A value is not finite, or the distribution cannot give it.</exception>
    public void Observe(string name, RealDistribution distribution, ReadOnlySpan<double> observed) =>
        _graph.Observe(name, distribution, observed);

    /// <inheritdoc cref="Model.Observe(string, RealDistribution, ReadOnlySpan{ValueRange})"/>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, RealDistribution distribution, ReadOnlySpan<ValueRange> observed) =>
        _graph.Observe(name, distribution, observed);

    /// <inheritdoc cref="Model.ObserveLogLikelihoods"/>
    public void ObserveLogLikelihoods(string name, Expr logLikelihoods, LikelihoodKind kind, ReadOnlySpan<double> observed,
        ReadOnlySpan<int> trials = default) =>
        _graph.ObserveLogLikelihoods(name, logLikelihoods, kind, observed, trials);

    /// <summary>Converts new observations of any number type to doubles and adds them.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// A value is missing, not finite or out of range for a double, or the distribution cannot give it.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe<T>(string name, RealDistribution distribution, ReadOnlySpan<T> observed)
        where T : struct, INumberBase<T> =>
        _graph.Observe(name, distribution, observed);

    /// <summary>Adds new counts of successes in known trials.</summary>
    /// <exception cref="ArgumentException">A count or its number of trials is missing.</exception>
    public void Observe(string name, SuccessDistribution distribution, BinomialResponse counts) =>
        _graph.Observe(name, distribution, counts);

    /// <inheritdoc cref="Model.Observe(string, Multinomial, MultinomialResponse)"/>
    public void Observe(string name, Multinomial distribution, MultinomialResponse counts) =>
        _graph.Observe(name, distribution, counts);

    /// <summary>Adds a log probability for each row of category counts.</summary>
    public void Observe(string name, DirichletMultinomial distribution, MultinomialResponse counts) =>
        _graph.Observe(name, distribution, counts);

    /// <inheritdoc cref="Model.Observe(string, Categorical, UnorderedAnswers)"/>
    public void Observe(string name, Categorical distribution, UnorderedAnswers answers) =>
        _graph.Observe(name, distribution, answers);

    /// <inheritdoc cref="Model.Observe(string, Categorical, IReadOnlyList{string}, MultinomialResponse)"/>
    public void Observe(string name, Categorical distribution, IReadOnlyList<string> labels, MultinomialResponse counts) =>
        _graph.Observe(name, distribution, labels, counts);

    /// <summary>Adds new counts with no known upper limit.</summary>
    /// <exception cref="ArgumentException">A count is missing.</exception>
    public void Observe(string name, CountDistribution distribution, PoissonResponse counts) =>
        _graph.Observe(name, distribution, counts);

    /// <inheritdoc cref="Model.Observe(string, CountDistribution, ReadOnlySpan{CountRange})"/>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, CountDistribution distribution, ReadOnlySpan<CountRange> counts) =>
        _graph.Observe(name, distribution, counts);

    /// <summary>Adds a batch of regression rows, with optional deviations on the linear predictor.</summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="spec">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design, such as <see cref="FittedCoefficients"/> gives.</param>
    /// <param name="standardDeviation">The standard deviation of Gaussian observations. Omit it for counts.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <exception cref="ArgumentNullException">Gaussian observations have no standard deviation.</exception>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? standardDeviation = null,
        Expr? additionalPredictor = null)
        => _graph.Observe(name, spec, coefficients, standardDeviation, additionalPredictor);

    /// <summary>Adds a batch of regression rows, with their optional inputs in one object.</summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="spec">The new rows, encoded with the training schema. It cannot have varying blocks.</param>
    /// <param name="coefficients">The coefficients of the design, such as <see cref="FittedCoefficients"/> gives.</param>
    /// <param name="options">The standard deviation and your own deviations, where the model has them.</param>
    /// <remarks>
    /// An update takes the same options as a model, except for <see cref="RegressionObservationOptions.Varying"/>. A
    /// <see cref="GroupEffect"/> belongs to the model that declared it, and an update is another model. Set
    /// <see cref="RegressionObservationOptions.AdditionalPredictor"/> to the sum of the effects of the varying columns. For
    /// each column, read the fitted deviations with <see cref="Fitted"/> and look up the group of each row with
    /// <see cref="Functions.ByRow"/>. Multiply a varying slope by its column of the design of the varying
    /// block for the new rows, with <see cref="Functions.DesignColumn"/>. A varying intercept needs no multiplication.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is null, or Gaussian observations have no standard deviation.</exception>
    /// <exception cref="ArgumentException">
    /// The options have group effects, the name is blank or in use, or an input does not fit the specification or this update.
    /// </exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks.</exception>
    public void ObserveWithOptions(string name, RegressionSpec spec, CoefficientExpr coefficients,
        RegressionObservationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        RefuseGroupEffects(options.Varying);
        _graph.ObserveWithOptions(name, spec, coefficients, options);
    }

    /// <summary>Adds a custom scalar log likelihood increment on the declared parameter scales.</summary>
    public void AddLogLikelihood(Expr increment)
    {
        _graph.AddLogDensity(increment);
        _increments.Add(increment);
    }

    /// <summary>Declares future responses with any continuous distribution, without adding evidence.</summary>
    public void Outcome(string name, RealDistribution distribution, int count) => _graph.Outcome(name, distribution, count);

    /// <summary>Declares future counts of successes in known trials, without adding evidence.</summary>
    public void Outcome(string name, SuccessDistribution distribution, ReadOnlySpan<int> trials) =>
        _graph.Outcome(name, distribution, trials);

    /// <inheritdoc cref="Model.Outcome(string, Multinomial, ReadOnlySpan{int})"/>
    public void Outcome(string name, Multinomial distribution, ReadOnlySpan<int> trials) =>
        _graph.Outcome(name, distribution, trials);

    /// <summary>Copies the trial totals for future rows of category counts. Predictions list cells in row order.</summary>
    public void Outcome(string name, DirichletMultinomial distribution, ReadOnlySpan<int> trials) =>
        _graph.Outcome(name, distribution, trials);

    /// <inheritdoc cref="Model.Outcome(string, Categorical, IReadOnlyList{string}, int)"/>
    public void Outcome(string name, Categorical distribution, IReadOnlyList<string> labels, int count) =>
        _graph.Outcome(name, distribution, labels, count);

    /// <inheritdoc cref="Model.Outcome(string, Categorical, IReadOnlyList{string}, ReadOnlySpan{int})"/>
    public void Outcome(string name, Categorical distribution, IReadOnlyList<string> labels, ReadOnlySpan<int> trials) =>
        _graph.Outcome(name, distribution, labels, trials);

    /// <summary>Declares future counts with no known upper limit, without adding evidence.</summary>
    public void Outcome(string name, CountDistribution distribution, int count) => _graph.Outcome(name, distribution, count);

    /// <summary>Declares future regression rows with the same schema and offset rules as the training data.</summary>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null,
        Expr? additionalPredictor = null)
        => _graph.Outcome(name, spec, rows, coefficients, offset, trials, standardDeviation, additionalPredictor);

    /// <summary>Declares future regression rows, with their optional inputs in one object.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="spec">The training specification. It cannot have varying blocks.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design, such as <see cref="FittedCoefficients"/> gives.</param>
    /// <param name="options">The inputs that the new rows need, such as trials for binomial data.</param>
    /// <remarks>
    /// An update takes the same options as a model, except for <see cref="RegressionOutcomeOptions.Varying"/>. For group
    /// effects, set <see cref="RegressionOutcomeOptions.AdditionalPredictor"/> as <see cref="ObserveWithOptions"/> explains.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is null, or a Gaussian outcome has no standard deviation.</exception>
    /// <exception cref="ArgumentException">
    /// The options have group effects, the name is blank or in use, or an input does not fit the specification, the rows or
    /// this update.
    /// </exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks.</exception>
    public void OutcomeWithOptions(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        RegressionOutcomeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        RefuseGroupEffects(options.Varying);
        _graph.OutcomeWithOptions(name, spec, rows, coefficients, options);
    }

    private static void RefuseGroupEffects(IReadOnlyList<GroupEffect> varying)
    {
        if (varying.Count != 0)
        {
            throw new ArgumentException("An update takes no group effects. Use a specification without varying blocks, and add " +
                "the deviations with AdditionalPredictor.", RegressionNames.Options.Varying);
        }
    }

    /// <summary>Returns this batch's named calculations and expected responses for each joint draw.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/> lacks a required input, has incompatible parameters or does not come from
    /// an application of this batch's current evidence.
    /// </exception>
    /// <exception cref="InvalidOperationException">An observation or outcome has no mean.</exception>
    public Predictions PredictExpectedResponse(ParameterDraws source, CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken);

    /// <summary>Simulates observations and future outcomes declared in this batch in joint draw order.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/> lacks a required input, has incompatible parameters or does not come from
    /// an application of this batch's current evidence.
    /// </exception>
    /// <exception cref="InvalidOperationException">An observation or outcome has no draw function.</exception>
    public Predictions Simulate(ParameterDraws source, ulong seed, CancellationToken cancellationToken = default)
        => Generate(source, seed, cancellationToken);

    private Predictions Generate(ParameterDraws source, ulong? seed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        var plan = Prepare();
        return new CompiledModel(plan).GenerateUpdate(source, _source, plan, seed, token);
    }

    /// <summary>Conditions on the new batch. Each call starts from the same source draws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number of proposals per draw is less than one.</exception>
    /// <remarks>
    /// Each draw's raw weight is multiplied by the likelihood of the new observations at that draw. The result
    /// uses normalized weights, with optional smoothing of large weights. Check
    /// <see cref="UpdateDiagnostics.RefitRecommended"/> before interpreting the result.
    /// <para>
    /// When adding parameters, draw <paramref name="drawsEach"/> independent conditional proposals per
    /// source draw. Without new parameters, use each source draw once. Priors cancel against proposals.
    /// </para>
    /// </remarks>
    /// <exception cref="ArithmeticException">
    /// In a draw that still has weight, a log likelihood is NaN or positive infinity, a sum of finite log weights
    /// overflows, or a continuous distribution has an invalid input, such as a scale that rounded to zero.
    /// A custom log probability above zero has the same result. See <see cref="Model.ObserveLogLikelihoods"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">A new parameter has a prior without a draw function.</exception>
    public UpdatedPosterior Update(int drawsEach = 1, ulong? seed = null, bool smooth = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(drawsEach);
        cancellationToken.ThrowIfCancellationRequested();
        return CompiledModel.ApplyUpdate(_source, Prepare(), drawsEach, seed ?? _source.Seed, smooth, cancellationToken);
    }

    private UpdatePlan Prepare()
    {
        var inputs = _inputs.Select(pair => (_source[pair.Key], pair.Value.Offset)).ToArray();
        var retained = _source.Variables.Where(v => _retained.Contains(v.Name)).ToArray();
        return _graph.PrepareUpdate(inputs, retained, _increments);
    }
}

internal sealed record UpdatePlan(int CoordinateCount, (VariableDraws Variable, int Offset)[] Inputs,
    VariableDraws[] Retained, ModelParameter[] Parameters, ParameterPrior[] Priors, NamedOutput[] Outputs, Expr[] Evidence,
    ObservedFactor[] Continuous, OutcomeSpec[] Outcomes, Expr? Target, object DensityId)
{
    internal object? EvidenceId => Evidence.Length == 0 ? null : DensityId;
}
