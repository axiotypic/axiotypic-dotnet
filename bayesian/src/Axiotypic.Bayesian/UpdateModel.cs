// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Additional observations and conditional priors evaluated against an immutable set of joint draws.</summary>
/// <remarks>
/// Use Fitted to read an existing quantity and Retain to include it in the result. Declare only
/// new evidence. For the next batch begin another update on the returned posterior.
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
    public Expr Fitted(string name)
    {
        if (!_inputs.TryGetValue(name, out var input))
        {
            var variable = _source[name];
            var node = _graph.UpdateInput(variable.Length, variable.Dimension);
            // A unit interval value can round to 0 or 1. Start from its log odds, so that both logarithms stay finite.
            var value = variable.ColumnSupports is { } supports ? Model.FittedColumns(node, supports)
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

    /// <summary>Draws a new coefficient for each column of a design from any continuous prior.</summary>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, RealDistribution prior) =>
        _graph.Coefficients(name, schema, prior);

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

    /// <summary>Adds a log probability for each row of category counts.</summary>
    public void Observe(string name, DirichletMultinomial distribution, MultinomialResponse counts) =>
        _graph.Observe(name, distribution, counts);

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

    /// <summary>Copies the trial totals for future rows of category counts. Predictions list cells in row order.</summary>
    public void Outcome(string name, DirichletMultinomial distribution, ReadOnlySpan<int> trials) =>
        _graph.Outcome(name, distribution, trials);

    /// <summary>Declares future counts with no known upper limit, without adding evidence.</summary>
    public void Outcome(string name, CountDistribution distribution, int count) => _graph.Outcome(name, distribution, count);

    /// <summary>Declares future regression rows with the same schema and offset rules as the training data.</summary>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null,
        Expr? additionalPredictor = null)
        => _graph.RegressionOutcome(name, spec, rows, coefficients, offset, trials, standardDeviation, additionalPredictor);

    /// <summary>Returns this batch's named calculations and expected responses for each joint draw.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/> lacks a required input, has incompatible parameters or does not come from
    /// an application of this batch's current evidence.
    /// </exception>
    public Predictions PredictExpectedResponse(ParameterDraws source, CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken);

    /// <summary>Simulates observations and future outcomes declared in this batch in joint draw order.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/> lacks a required input, has incompatible parameters or does not come from
    /// an application of this batch's current evidence.
    /// </exception>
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
    /// <remarks>
    /// When adding parameters, draw <paramref name="drawsEach"/> independent conditional proposals per
    /// source draw. Without new parameters, use each source draw once. Priors cancel against proposals.
    /// </remarks>
    /// <exception cref="ArithmeticException">
    /// In a draw that still has weight, a log likelihood is not a number or is plus infinity, or a continuous distribution
    /// has an input that it does not accept, such as a scale that rounded to zero.
    /// </exception>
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

public sealed partial class Model
{
    // Reserve omitted parameter names too. An unrelated new variable must never satisfy
    // an original fitted model's prediction binding by name.
    internal void ReserveInputs(ParameterDraws source)
    {
        _names.UnionWith(source.Parameters.Select(block => block.Name));
        _names.UnionWith(source.Variables.Select(variable => variable.Name));
    }

    internal Expr UpdateInput(int length, Dimension? dimension)
    {
        var input = new Expr(Operation.Fitted, length, owner: _owner, offset: _count, dimension: dimension);
        _count = checked(_count + length);
        return input;
    }

    internal UpdatePlan PrepareUpdate((VariableDraws, int)[] inputs, VariableDraws[] retained, List<Expr> custom)
        => new(_count, inputs, retained, [.. _parameters], [.. _priors], [.. _outputs],
            [.. _observations.Select(o => Functions.Sum(o.Terms)), .. custom],
            [.. _observations.Where(o => o.Continuous is not null)], [.. _outcomes], _target, _densityId);
}

public sealed partial class CompiledModel
{
    internal static UpdatedPosterior ApplyUpdate(ParameterDraws source, UpdatePlan plan, int drawsEach, ulong seed,
        bool smooth, CancellationToken token)
    {
        var update = checked(source.UpdateCount + 1);
        var copies = plan.Parameters.Length == 0 ? 1 : drawsEach;
        var draws = checked(source.Draws * copies);
        var raw = new double[checked(draws * source.Chains)];
        var variables = new VariableDraws[plan.Retained.Length + plan.Parameters.Length + plan.Outputs.Length];
        if (variables.Length == 0)
        {
            throw new InvalidOperationException("Retain a fitted variable or declare a new parameter or output.");
        }

        for (var i = 0; i < plan.Retained.Length; i++)
        {
            variables[i] = plan.Retained[i].Repeat(copies, token);
        }

        var laws = new PriorSampler[plan.Parameters.Length];
        var start = plan.Retained.Length;
        for (var i = 0; i < laws.Length; i++)
        {
            var block = plan.Parameters[i];
            laws[i] = PriorLaw(block, plan.Priors[i]);
            variables[start + i] = new VariableDraws(source.Chains, draws, block);
        }

        var outputStart = start + laws.Length;
        AllocateOutputs(plan.Outputs, variables, outputStart, source.Chains, draws);

        // Only the new likelihoods enter the ratio. Shared subexpressions are evaluated once per proposal.
        // The inputs of each continuous distribution come last. They are already part of the evidence.
        var roots = plan.Outputs.Select(o => o.Expression).Concat(plan.Evidence)
            .Concat(plan.Continuous.SelectMany(o => o.Continuous!.Inputs)).ToArray();
        var firstInput = plan.Outputs.Length + plan.Evidence.Length;
        var steps = CompileSteps(roots, out var length, out _, out var offsets);
        var workspace = new double[laws.Aggregate(length, (size, law) => Math.Max(size, law.Size))];
        var position = new double[plan.CoordinateCount];
        for (var c = 0; c < source.Chains; c++)
        {
            var rng = InferenceStreams.Create(seed, InferenceOperation.Update, update, c);
            for (var d = 0; d < draws; d++)
            {
                token.ThrowIfCancellationRequested();
                var parent = d / copies;
                if (source.IsExcluded(c, parent))
                {
                    raw[c * draws + d] = double.NegativeInfinity;
                    for (var i = start; i < variables.Length; i++)
                    {
                        variables[i].MarkExcluded(c, d);
                    }

                    continue;
                }

                foreach (var (variable, offset) in plan.Inputs)
                {
                    variable.CopyFittedInput(c, parent, position.AsSpan(offset, variable.Length));
                }

                for (var i = 0; i < laws.Length; i++)
                {
                    DrawPrior(plan.Parameters[i], laws[i], variables[start + i], position, workspace, rng, c, d);
                }

                Run(steps, position, workspace);

                for (var i = 0; i < plan.Outputs.Length; i++)
                {
                    var output = variables[outputStart + i];
                    output.Store(c, d, workspace.AsSpan(offsets[i], output.Length), ParameterTransform.Identity);
                }

                var increment = 0.0;
                for (var i = plan.Outputs.Length; i < firstInput; i++)
                {
                    increment += workspace[offsets[i]];
                }

                // Minus infinity rules a draw out for good. A scale that rounded to zero gives it too, but says nothing
                // about the draw. An input that the distribution refuses never gives a finite density.
                if (!double.IsFinite(increment))
                {
                    CheckInputs(plan.Continuous, workspace, offsets.AsSpan(firstInput), c, d);
                }

                raw[c * draws + d] = source.Accumulate(c, parent, increment);
            }
        }

        return new UpdatedPosterior(source, variables, [.. source.Parameters, .. plan.Parameters], raw, seed, smooth, token, plan);
    }
}
