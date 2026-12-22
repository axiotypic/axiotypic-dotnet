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
            variables[i] = new PosteriorVariable(1, draws, block.Name, block.Length, block.Axis, block.Schema, false);
        }

        AllocateOutputs(variables, Parameters.Count, 1, draws);
        var rng = InferenceStreams.Create(seed, InferenceOperation.Prior, 0, 0);
        var position = new double[Dimension];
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
    public Predictions Predict(ParameterDraws source, CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken);

    /// <summary>Simulates one independent observation per outcome element conditional on each joint draw.</summary>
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
        UpdatePlan? update = null, uint batch = 0)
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

        var laws = new Law[_outcomes.Length];
        var size = seed.HasValue ? 0 : OutputWorkspaceLength;
        var length = 0;
        for (var i = 0; i < laws.Length; i++)
        {
            var outcome = _outcomes[i];
            laws[i] = new Law(outcome);
            size = Math.Max(size, laws[i].Size);
            length = Math.Max(length, outcome.Length);
            variables[outputCount + i] = new PosteriorVariable(source.Chains, source.Draws, outcome.Name,
                outcome.Length, new Axis("observation", outcome.Length), null, !seed.HasValue);
        }

        var inputs = update is null ? Bind(source) : null;
        var bindings = update is null ? [] : BindUpdate(source, update, laws, !seed.HasValue);
        var position = new double[Dimension];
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
                if (source.IsExcluded(chain, draw) ||
                    seed.HasValue && source.Importance?.Normalised[chain * source.Draws + draw] == 0)
                {
                    foreach (var variable in variables)
                    {
                        variable.MarkExcluded(chain, draw);
                    }

                    continue;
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
                            variable.CopyValues(chain, draw, destination);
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
                    laws[i].Generate(position, workspace, values, rng, chain, draw);
                    variable.Store(chain, draw, values, ParameterTransform.Identity);
                }
            }
        }

        return new Predictions(source, seed, variables);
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

    private PosteriorVariable[] Bind(ParameterDraws source)
    {
        var inputs = new PosteriorVariable[Parameters.Count];
        for (var i = 0; i < Parameters.Count; i++)
        {
            var block = Parameters[i];
            if (i >= source.Parameters.Count || !ReferenceEquals(block, source.Parameters[i]))
            {
                throw new ArgumentException($"Use draws of '{block.Name}' from this model.", nameof(source));
            }

            inputs[i] = source.Variables.FirstOrDefault(v => v.Name == block.Name)
                ?? throw new ArgumentException($"The draws omit '{block.Name}'.", nameof(source));
        }

        return inputs;
    }

    internal void AllocateOutputs(PosteriorVariable[] variables, int start, int chains, int draws)
    {
        for (var i = 0; i < Outputs.Count; i++)
        {
            var output = Outputs[i];
            variables[start + i] = new PosteriorVariable(chains, draws, output.Name, output.Expression.Length,
                output.Axis, null, true);
        }
    }

    private readonly record struct PriorSampler(Law? Gaussian, double[]? Shapes)
    {
        internal int Size => Gaussian?.Size ?? 0;
    }

    private static PriorSampler PriorLaw(ParameterBlock block, ParameterPrior distribution)
    {
        if (distribution.PartialShapes is { } shapes)
        {
            return new PriorSampler(null, shapes);
        }

        var prior = distribution.Gaussian ?? throw new InvalidOperationException($"Missing prior for '{block.Name}'.");
        var law = new Law(new(block.Name, block.Length, prior.Mean, prior.StandardDeviation, null));
        return new PriorSampler(law, null);
    }

    private static void DrawPrior(ParameterBlock block, PriorSampler law, PosteriorVariable variable, double[] position,
        double[] workspace, IRandomSource rng, int chain, int draw)
    {
        var values = position.AsSpan(block.Offset, block.Length);
        // Prior expressions depend only on preceding blocks. Later blocks see the same
        // transformed coordinates as the log-density graph.
        if (law.Shapes is { } shapes)
        {
            for (var j = 0; j < values.Length; j++)
            {
                values[j] = PartialCorrelation.Sample(shapes[j], rng);
            }
        }
        else
        {
            law.Gaussian!.Generate(position, workspace, values, rng, chain, draw);
        }

        if (block.Transform == ParameterTransform.Log)
        {
            values[0] = Math.Log(Math.Abs(values[0]));
        }

        variable.Store(chain, draw, values, block.Transform);
    }

    // A forward-only plan. It never evaluates the likelihood or allocates gradient storage.
    private sealed class Law
    {
        private readonly OutcomeSpec _spec;
        private readonly Step[] _plan;
        private readonly int[] _offsets;

        internal Law(OutcomeSpec spec)
        {
            _spec = spec;
            Expr[] inputs = spec.StandardDeviation is { } sd ? [spec.Mean, sd] : [spec.Mean];
            _plan = CompileSteps(inputs, out var size, out _, out _offsets);
            Size = size;
        }

        internal int Size { get; }

        internal IEnumerable<int> InputOffsets =>
            _plan.Where(s => s.Node.Operation is Operation.Parameter or Operation.Fitted).Select(s => s.Node.Offset);

        internal void Generate(ReadOnlySpan<double> position, Span<double> workspace, Span<double> values,
            IRandomSource? rng, int chain, int draw)
        {
            foreach (var step in _plan)
            {
                var output = workspace.Slice(step.Start, step.Node.Length);
                step.Forward(position, workspace, output);
                foreach (var value in output)
                {
                    if (!double.IsFinite(value))
                    {
                        throw new ArithmeticException($"Invalid '{_spec.Name}' at chain {chain}, draw {draw}.");
                    }
                }
            }

            for (var i = 0; i < values.Length; i++)
            {
                var mean = workspace[_offsets[0] + (_spec.Mean.Length == 1 ? 0 : i)];
                if (_spec.StandardDeviation is { } scale)
                {
                    var sd = workspace[_offsets[1] + (scale.Length == 1 ? 0 : i)];
                    if (sd <= 0)
                    {
                        throw new ArithmeticException($"Invalid scale for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                    }

                    values[i] = rng is null ? mean : Math.FusedMultiplyAdd(sd, NormalDistribution.Standard.Sample(rng), mean);
                }
                else if (_spec.Trials is { } trials)
                {
                    values[i] = rng is null ? mean * trials[i] : rng.NextBinomial(trials[i], mean);
                }
                else
                {
                    if (rng is not null && mean > int.MaxValue)
                    {
                        throw new OverflowException($"Poisson mean too large for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                    }

                    values[i] = rng is null ? mean : rng.NextPoisson(mean);
                }
            }
        }
    }
}
