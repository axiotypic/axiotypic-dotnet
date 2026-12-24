// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed partial class CompiledModel
{
    private readonly ParameterPrior[]? _priors;
    private readonly OutcomeSpec[] _outcomes;

    /// <summary>Draws the joint prior and evaluates named outputs, without warm-up or conditioning on observations.</summary>
    /// <remarks>A free parameter or custom log factor has no known generative law and prevents prior sampling.</remarks>
    public PriorDraws SamplePrior(int draws, ulong seed, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draws);
        cancellationToken.ThrowIfCancellationRequested();
        if (_priors is null)
        {
            throw new InvalidOperationException("Cannot draw a prior in the presence of custom log factors.");
        }

        var laws = new PriorSampler[Parameters.Count];
        var variables = new PosteriorVariable[Parameters.Count + Outputs.Count];
        for (var i = 0; i < Parameters.Count; i++)
        {
            var block = Parameters[i];
            laws[i] = PriorLaw(block, _priors[i]);
            variables[i] = new PosteriorVariable(1, draws, block.Name, block.Length, block.Dimension, block.Schema, false);
        }

        AllocateOutputs(variables, Parameters.Count, 1, draws);
        var rng = InferenceStreams.Create(seed, InferenceOperation.Prior, 0, 0);
        var position = new double[CoordinateCount];
        var workspace = new double[Math.Max(OutputWorkspaceLength, laws.Max(law => law.Size))];
        for (var draw = 0; draw < draws; draw++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < Parameters.Count; i++)
            {
                DrawPrior(Parameters[i], laws[i], variables[i], position, workspace, rng, 0, draw);
            }

            EvaluateOutputs(position, workspace, variables, 0, draw, Parameters.Count);
        }

        return new PriorDraws(seed, variables, Parameters);
    }

    /// <summary>Returns named calculations and conditional response means in the original joint draw order.</summary>
    /// <remarks>
    /// It leaves out a response whose mean does not exist in every draw. See <see cref="Predictions"/>.
    /// </remarks>
    public Predictions Predict(ParameterDraws source, CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken);

    /// <summary>Returns expected responses conditional on seeded draws of previously unseen group effects.</summary>
    /// <remarks>Use the same seed as Simulate to reuse the group draws without adding observation noise.</remarks>
    public Predictions PredictWithNewGroups(ParameterDraws source, ulong seed, CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken, groupSeed: seed);

    /// <summary>Simulates each outcome conditional on a joint draw, preserving within-process covariance.</summary>
    public Predictions Simulate(ParameterDraws source, ulong seed, CancellationToken cancellationToken = default)
        => Generate(source, seed, cancellationToken);

    internal Predictions GenerateUpdate(ParameterDraws source, ParameterDraws parent, UpdatePlan plan,
        ulong? seed, CancellationToken token)
    {
        var index = 0;
        foreach (var block in parent.Parameters.Concat(plan.Parameters))
        {
            if (index >= source.Parameters.Count || !ReferenceEquals(block, source.Parameters[index++]))
            {
                throw new ArgumentException("Use draws from this update graph.", nameof(source));
            }
        }

        return Generate(source, seed, token, plan, checked(parent.UpdateCount + 1));
    }

    private Predictions Generate(ParameterDraws source, ulong? seed, CancellationToken cancellationToken,
        UpdatePlan? update = null, uint batch = 0, ulong? groupSeed = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var outputCount = seed.HasValue ? 0 : Outputs.Count;
        var variables = new PosteriorVariable[outputCount + _outcomes.Length];
        if (variables.Length == 0)
        {
            throw new InvalidOperationException("Declare outcomes or observations before simulation, or outputs for prediction.");
        }

        if (!seed.HasValue)
        {
            AllocateOutputs(variables, 0, source.Chains, source.Draws);
        }

        // The reason why a response has no mean in some draw. It must not stop the predictions of everything else.
        var reasons = new string?[_outcomes.Length];
        var laws = new Law[_outcomes.Length];
        var size = seed.HasValue ? 0 : OutputWorkspaceLength;
        var length = 0;
        for (var i = 0; i < laws.Length; i++)
        {
            var outcome = _outcomes[i];
            laws[i] = new Law(outcome, seed.HasValue);
            size = Math.Max(size, laws[i].Size);
            length = Math.Max(length, outcome.Length);
            variables[outputCount + i] = new PosteriorVariable(source.Chains, source.Draws, outcome.Name,
                outcome.Length, new Dimension("observation", outcome.Length), null, !seed.HasValue);
        }

        var groupCount = laws.Length == 0 ? 0 : laws.Max(law => law.GroupSlots);
        groupSeed ??= seed;
        if (groupCount != 0 && groupSeed is null)
        {
            throw new InvalidOperationException("Use PredictWithNewGroups or Simulate with a seed for unseen groups.");
        }

        // Stream selection belongs to the declaration even if all its keys happen to be fitted.
        var drawNoise = seed.HasValue && _outcomes.Any(outcome => outcome.UseDrawStream);
        var innovations = new double[groupCount];
        var inputs = update is null ? Bind(source, cancellationToken) : null;
        var bindings = update is null ? [] : BindUpdate(source, update, laws, !seed.HasValue);
        var position = new double[CoordinateCount];
        var workspace = new double[size];
        var buffer = new double[length];
        for (var chain = 0; chain < source.Chains; chain++)
        {
            var rng = !seed.HasValue ? null : update is null
                ? InferenceStreams.Create(seed.Value, InferenceOperation.Predict, source.UpdateCount, chain)
                : InferenceStreams.Create(seed.Value, InferenceOperation.UpdatePredict, batch, chain);
            for (var draw = 0; draw < source.Draws; draw++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Keep finite conditional means for recoverable draws. Simulating a zero-mass
                // row cannot affect the estimate and may exceed a count generator's domain.
                if (source.SkipPrediction(chain, draw, seed.HasValue))
                {
                    foreach (var variable in variables)
                    {
                        variable.MarkExcluded(chain, draw);
                    }

                    continue;
                }

                // Each joint draw has its own streams. Appending an outcome or skipping a
                // zero-weight draw cannot shift other rows or the existing observation stream.
                var index = (long)chain * source.Draws + draw;
                var future = drawNoise
                    ? InferenceStreams.Create(seed!.Value, InferenceOperation.NewGroupObservation, source.UpdateCount, index)
                    : null;
                if (groupCount != 0)
                {
                    var groupRng = InferenceStreams.Create(groupSeed!.Value, InferenceOperation.NewGroup, source.UpdateCount, index);
                    for (var j = 0; j < innovations.Length; j++)
                    {
                        innovations[j] = NormalDistribution.Standard.Sample(groupRng);
                    }
                }

                if (inputs is not null)
                {
                    RestorePosition(inputs, position, chain, draw);
                }
                else
                {
                    foreach (var (variable, offset, fitted) in bindings)
                    {
                        var destination = position.AsSpan(offset, variable.Length);
                        if (fitted)
                        {
                            variable.CopyFittedInput(chain, draw, destination);
                        }
                        else
                        {
                            variable.RestorePosition(chain, draw, destination);
                        }
                    }
                }

                if (!seed.HasValue)
                {
                    EvaluateOutputs(position, workspace, variables, chain, draw, 0);
                }

                for (var i = 0; i < laws.Length; i++)
                {
                    var variable = variables[outputCount + i];
                    var values = buffer.AsSpan(0, variable.Length);
                    var noise = _outcomes[i].UseDrawStream ? future : rng;
                    reasons[i] ??= laws[i].Generate(position, workspace, values, noise, chain, draw, innovations);
                    if (reasons[i] is not null)
                    {
                        continue;
                    }

                    if (noise is not null && _outcomes[i].Distribution is { } distribution)
                    {
                        var transform = Model.TransformOf(distribution.Support);
                        foreach (ref var value in values)
                        {
                            value = PosteriorVariable.FromCoordinate(value, transform);
                            if (value == 0 && distribution.RaisesRoundedZero)
                            {
                                value = double.Epsilon;
                            }
                        }
                    }

                    variable.Store(chain, draw, values, ParameterTransform.Identity);
                }
            }
        }

        (string Name, string Reason)[] omitted = [.. _outcomes.Zip(reasons)
            .Where(pair => pair.Second is not null).Select(pair => (pair.First.Name, pair.Second!))];
        PosteriorVariable[] known = [.. variables.Where((_, i) => i < outputCount || reasons[i - outputCount] is null)];
        if (known.Length == 0)
        {
            Predictions.CheckMean(omitted, omitted[0].Name);
        }

        return new Predictions(source, groupSeed, known, omitted);
    }

    // A prior can depend on an omitted population variable even when the sampled effect
    // suffices for prediction. Bind only inputs used by the requested forward calculations.
    private (PosteriorVariable Variable, int Offset, bool Fitted)[] BindUpdate(ParameterDraws source,
        UpdatePlan plan, Law[] laws, bool includeOutputs)
    {
        var needed = laws.SelectMany(law => law.InputOffsets).ToHashSet();
        if (includeOutputs)
        {
            needed.UnionWith(_outputSteps.Where(s => s.Node.Operation is Operation.Parameter or Operation.Fitted).Select(s => s.Node.Offset));
        }

        var slots = plan.Inputs.Select(x => (x.Variable.Name, x.Offset, Origin: (object?)x.Variable.Origin))
            .Concat(plan.Parameters.Select(x => (x.Name, x.Offset, Origin: (object?)null)));
        var result = new List<(PosteriorVariable, int, bool)>();
        foreach (var (name, offset, origin) in slots)
        {
            if (!needed.Contains(offset))
            {
                continue;
            }

            var variable = source.Variables.FirstOrDefault(v => v.Name == name);
            if (variable is null || origin is not null && variable.Origin != origin)
            {
                throw new ArgumentException($"Retain '{name}' for prediction.", nameof(source));
            }

            result.Add((variable, offset, origin is not null));
        }

        return [.. result];
    }

    private void RestorePosition(PosteriorVariable[] inputs, Span<double> position, int chain, int draw)
    {
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i].RestorePosition(chain, draw, position.Slice(Parameters[i].Offset, Parameters[i].Length));
        }
    }

    private PosteriorVariable[] Bind(ParameterDraws source, CancellationToken token = default)
    {
        var inputs = new PosteriorVariable[Parameters.Count];
        for (var i = 0; i < Parameters.Count; i++)
        {
            var block = Parameters[i];
            var drawn = i < source.Parameters.Count ? source.Parameters[i] : null;
            if (source.IsReloaded)
            {
                CheckSavedBlock(block, drawn);
            }
            else if (!ReferenceEquals(block, drawn))
            {
                throw new ArgumentException($"Use draws of '{block.Name}' from this model.", nameof(source));
            }

            inputs[i] = source.Variables.FirstOrDefault(v => v.Name == block.Name)
                ?? throw new ArgumentException($"The draws omit '{block.Name}'.", nameof(source));
        }

        if (source.IsReloaded)
        {
            if (Parameters.Count < source.KnownParameterCount)
            {
                throw Mismatch($"The file has the parameter '{source.Parameters[Parameters.Count].Name}', and the model does not.");
            }

            CheckSavedOutputs(source, inputs, token);
        }

        return inputs;
    }

    internal void AllocateOutputs(PosteriorVariable[] variables, int start, int chains, int draws)
    {
        for (var i = 0; i < Outputs.Count; i++)
        {
            var output = Outputs[i];
            variables[start + i] = new PosteriorVariable(chains, draws, output.Name, output.Expression.Length,
                output.Dimension, null, true)
            {
                EffectColumn = output.EffectColumn,
            };
        }
    }

    private readonly record struct PriorSampler(Law? Law, double[]? Partials)
    {
        internal int Size => Law?.Size ?? 0;
    }

    private static PriorSampler PriorLaw(ParameterBlock block, ParameterPrior prior)
    {
        if (prior.PartialShapes is { } shapes)
        {
            return new PriorSampler(null, shapes);
        }

        var distribution = prior.Distribution ?? throw new InvalidOperationException($"Missing prior for '{block.Name}'.");
        return new PriorSampler(new Law(
            new(block.Name, block.Length, distribution.Mean, null, Distribution: distribution), draws: true), null);
    }

    private static void DrawPrior(ParameterBlock block, PriorSampler law, PosteriorVariable variable, double[] position,
        double[] workspace, IRandomSource rng, int chain, int draw)
    {
        var values = position.AsSpan(block.Offset, block.Length);
        // Prior expressions depend only on preceding blocks. Later blocks see the same
        // transformed coordinates as the log-density graph.
        if (law.Partials is { } shapes)
        {
            for (var j = 0; j < values.Length; j++)
            {
                values[j] = PartialCorrelation.Sample(shapes[j], rng);
            }
        }
        else
        {
            law.Law!.Generate(position, workspace, values, rng, chain, draw);
        }

        variable.Store(chain, draw, values, block.Transform);
    }

    // A forward-only plan. It never evaluates the likelihood or allocates gradient storage.
    // For a continuous distribution the random values are unconstrained coordinates.
    private sealed class Law
    {
        private readonly OutcomeSpec _spec;
        private readonly Step[] _plan;
        private readonly int[] _offsets;
        private readonly double[] _inputs;

        internal Law(OutcomeSpec spec, bool draws)
        {
            _spec = spec;
            _inputs = new double[spec.Distribution?.Inputs.Length ?? 0];
            // A random value needs no mean, which can overflow on its own.
            // Only compile the process hyperparameters, never its observed residuals.
            Expr[] inputs = spec.Distribution is { } distribution
                    ? draws ? distribution.Inputs : [.. distribution.Inputs, spec.Mean]
                : spec.Shapes is { } shapes ? [spec.Mean, shapes.Alpha, shapes.Beta]
                : spec.Overdispersion is { } overdispersion ? [spec.Mean, overdispersion]
                : spec.ProcessTerms?.Right is { } parameters ? [spec.Mean, parameters] : [spec.Mean];
            _plan = CompileSteps(inputs, out var size, out _, out _offsets);
            Size = checked(size + (spec.ProcessTerms?.Process?.WorkspaceLength ?? 0));
            foreach (var step in _plan)
            {
                if (step.Node.Operation == Operation.PredictiveNormal)
                {
                    GroupSlots = Math.Max(GroupSlots, step.Node.Indices!.Max() + 1);
                }
            }
        }

        internal int GroupSlots { get; }
        internal int Size { get; }

        internal IEnumerable<int> InputOffsets =>
            _plan.Where(s => s.Node.Operation is Operation.Parameter or Operation.Fitted).Select(s => s.Node.Offset);

        // Returns why the response has no mean in this draw, or null if it wrote the values.
        internal string? Generate(ReadOnlySpan<double> position, Span<double> workspace, Span<double> values,
            IRandomSource? rng, int chain, int draw, ReadOnlySpan<double> innovations = default)
        {
            string? reason = null;
            foreach (var step in _plan)
            {
                var output = workspace.Slice(step.Start, step.Node.Length);
                if (step.Node.Operation == Operation.PredictiveNormal)
                {
                    for (var j = 0; j < output.Length; j++)
                    {
                        output[j] = innovations[step.Node.Indices![j]];
                    }
                }
                else
                {
                    step.Forward(position, workspace, output);
                }

                foreach (var value in output)
                {
                    if (!double.IsFinite(value))
                    {
                        if (step.Node.Process is { } processNode)
                        {
                            throw new ArithmeticException($"{processNode.FailureMessage} Failed at chain {chain}, draw {draw}.");
                        }

                        // The nodes that use a missing mean have no value either.
                        reason ??= step.Node.Function?.MissingReason;
                        if (reason is null)
                        {
                            throw new ArithmeticException($"Invalid '{_spec.Name}' at chain {chain}, draw {draw}.");
                        }
                    }
                }
            }

            if (_spec.ProcessTerms?.Process is { } process)
            {
                var mean = workspace.Slice(_offsets[0], _spec.Mean.Length);
                if (mean.Length == 1)
                {
                    values.Fill(mean[0]);
                }
                else
                {
                    mean.CopyTo(values);
                }

                if (rng is not null)
                {
                    process.Generate(workspace.Slice(_offsets[1], 3), workspace[(Size - process.WorkspaceLength)..Size],
                        values, rng, chain, draw);
                }

                return null;
            }

            if (_spec.Distribution is { } distribution)
            {
                // This also checks the inputs, whether or not they give a mean.
                GenerateReal(distribution, workspace, values, rng, chain, draw);
                return reason;
            }

            for (var i = 0; i < values.Length; i++)
            {
                var mean = workspace[_offsets[0] + (_spec.Mean.Length == 1 ? 0 : i)];
                if (_spec.Shapes is { } shapes)
                {
                    var alpha = workspace[_offsets[1] + (shapes.Alpha.Length == 1 ? 0 : i)];
                    var beta = workspace[_offsets[2] + (shapes.Beta.Length == 1 ? 0 : i)];
                    if (alpha <= 0 || beta <= 0)
                    {
                        throw new ArithmeticException($"Invalid shape for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                    }

                    if (rng is null)
                    {
                        values[i] = mean * _spec.Trials![i];
                        continue;
                    }

                    var probability = PosteriorVariable.Logistic(rng.NextBetaLogit(alpha, beta));
                    values[i] = rng.NextBinomial(_spec.Trials![i], probability);
                }
                else if (_spec.Trials is { } trials)
                {
                    if (!BinomialKernels.IsProbability(mean))
                    {
                        throw new ArithmeticException($"Invalid probability for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                    }

                    values[i] = rng is null ? mean * trials[i] : rng.NextBinomial(trials[i], mean);
                }
                else
                {
                    if (_spec.Overdispersion is { } overdispersion)
                    {
                        var k = workspace[_offsets[1] + (overdispersion.Length == 1 ? 0 : i)];
                        if (mean < 0 || k < 0)
                        {
                            throw new ArithmeticException(
                                $"Invalid mean or overdispersion for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                        }

                        // A Poisson count with a gamma rate is a negative binomial count.
                        mean = rng is null ? mean : NegativeBinomial.NextRate(rng, mean, k);
                    }

                    if (rng is not null && mean > int.MaxValue)
                    {
                        throw new OverflowException($"Poisson mean too large for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                    }

                    values[i] = rng is null ? mean : rng.NextPoisson(mean);
                }
            }

            return null;
        }

        private void GenerateReal(RealDistribution distribution, ReadOnlySpan<double> workspace, Span<double> values,
            IRandomSource? rng, int chain, int draw)
        {
            for (var i = 0; i < values.Length; i++)
            {
                for (var j = 0; j < _inputs.Length; j++)
                {
                    _inputs[j] = workspace[_offsets[j] + (distribution.Inputs[j].Length == 1 ? 0 : i)];
                }

                if (!distribution.Accepts(_inputs))
                {
                    throw new ArithmeticException(
                        $"Invalid {distribution.InputName} for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                }

                values[i] = rng is null ? workspace[_offsets[^1] + (_spec.Mean.Length == 1 ? 0 : i)]
                    : distribution.Draw(_inputs, rng);
            }
        }
    }
}
