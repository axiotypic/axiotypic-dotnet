// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    private readonly ParameterPrior[]? _priors;
    private readonly OutcomeSpec[] _outcomes;

    /// <summary>Draws the joint prior and evaluates named outputs, without warm-up or conditioning on observations.</summary>
    /// <exception cref="InvalidOperationException">
    /// A parameter lacks a prior or draw function, or the model includes an unclassified log factor.
    /// </exception>
    public PriorDraws SamplePrior(int draws, ulong seed, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draws);
        cancellationToken.ThrowIfCancellationRequested();
        if (_priors is null)
        {
            throw new InvalidOperationException("Cannot draw a prior in the presence of custom log factors.");
        }

        var laws = new PriorSampler[Parameters.Count];
        var variables = new VariableDraws[Parameters.Count + Outputs.Count];
        for (var i = 0; i < Parameters.Count; i++)
        {
            var block = Parameters[i];
            laws[i] = PriorLaw(block, _priors[i]);
            variables[i] = new VariableDraws(1, draws, block);
        }

        AllocateOutputs(Outputs, variables, Parameters.Count, 1, draws);
        var rng = InferenceStreams.Create(seed, InferenceOperation.Prior, 0, 0);
        var position = new double[CoordinateCount];
        var workspace = new double[Math.Max(OutputWorkspaceLength, PriorSampler.Compile(laws))];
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

    /// <summary>Returns named calculations and expected responses, including expected successes, per joint draw.</summary>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    /// <exception cref="InvalidOperationException">An observation or outcome has no mean.</exception>
    public Predictions PredictExpectedResponse(ParameterDraws source, CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken);

    /// <summary>Returns expected responses conditional on seeded draws of previously unseen group effects.</summary>
    /// <remarks>Use the same seed as Simulate to reuse the group draws without adding observation noise.</remarks>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    /// <exception cref="InvalidOperationException">An observation or outcome has no mean.</exception>
    public Predictions PredictExpectedResponseWithNewGroups(ParameterDraws source, ulong seed,
        CancellationToken cancellationToken = default)
        => Generate(source, null, cancellationToken, groupSeed: seed);

    /// <summary>Simulates each outcome conditional on a joint draw, preserving within-process covariance.</summary>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    /// <exception cref="InvalidOperationException">An observation or outcome has no draw function.</exception>
    public Predictions Simulate(ParameterDraws source, ulong seed, CancellationToken cancellationToken = default)
        => Generate(source, seed, cancellationToken);

    internal Predictions GenerateUpdate(ParameterDraws source, ParameterDraws parent, UpdatePlan plan,
        ulong? seed, CancellationToken token)
        => new(source, seed, GenerateUpdateRows(source, parent, plan, seed, null, token));

    internal VariableDraws[] GenerateUpdateRows(ParameterDraws source, ParameterDraws parent, UpdatePlan plan,
        ulong? seed, PredictionReduction? reduction, CancellationToken token)
    {
        var index = 0;
        foreach (var block in parent.Parameters.Concat(plan.Parameters))
        {
            if (index >= source.Parameters.Count || !ReferenceEquals(block, source.Parameters[index++]))
            {
                throw new ArgumentException("Use draws from this update graph.", nameof(source));
            }
        }

        return GenerateRows(source, seed, reduction, token, plan, checked(parent.UpdateCount + 1));
    }

    private Predictions Generate(ParameterDraws source, ulong? seed, CancellationToken cancellationToken,
        ulong? groupSeed = null)
        => new(source, groupSeed ?? seed, GenerateRows(source, seed, null, cancellationToken, groupSeed: groupSeed));

    private VariableDraws[] GenerateRows(ParameterDraws source, ulong? seed, PredictionReduction? reduction,
        CancellationToken cancellationToken, UpdatePlan? update = null, uint batch = 0, ulong? groupSeed = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var outputCount = seed.HasValue ? 0 : Outputs.Count;
        if (outputCount == 0 && _outcomes.Length == 0)
        {
            throw new InvalidOperationException("Declare outcomes or observations before simulation, or outputs for prediction.");
        }

        // Check the original fit only for ordinary model predictions. An update has its own evidence.
        VariableDraws[]? inputs = null;
        if (update is null)
        {
            inputs = Bind(source, cancellationToken);
            if (HasDifferentFittedDensity(source))
            {
                throw new ArgumentException("The original fit and this model have different densities. Use the original " +
                    "compiled model or declare prediction rows with Outcome. To include new evidence, update or refit.",
                    nameof(source));
            }
        }
        else if (update.EvidenceId is { } evidence &&
            !source.AppliedUpdates.Contains(evidence, ReferenceEqualityComparer.Instance))
        {
            throw new ArgumentException("Call Update on this batch after adding evidence. Use its result or draws " +
                "derived from it. To predict without that evidence, declare an Outcome in a separate batch.", nameof(source));
        }

        var laws = new Law[_outcomes.Length];
        for (var i = 0; i < laws.Length; i++)
        {
            laws[i] = new Law(_outcomes[i], seed.HasValue);
        }

        // The compiled laws identify the required inputs. Check them before allocating draws or calling a statistic.
        var size = Math.Max(seed.HasValue ? 0 : OutputWorkspaceLength, Law.Compile(laws));
        var bindings = update is null ? [] : BindUpdate(source, update, laws, !seed.HasValue);
        var variables = reduction is null ? new VariableDraws[outputCount + _outcomes.Length] : [];
        if (!seed.HasValue)
        {
            AllocateOutputs(Outputs, variables, 0, source.Chains, source.Draws);
        }

        var observedIndex = 0;
        var selected = -1;
        SimulationRows? selectedRows = null;
        var length = 0;
        var dimensions = Array.ConvertAll(_outcomes, outcome => outcome.DimensionOf(seed.HasValue));
        for (var i = 0; i < laws.Length; i++)
        {
            var outcome = _outcomes[i];
            length = Math.Max(length, dimensions[i].Length);
            // Observations are the subsequence of outcomes that contribute to the likelihood.
            var observed = observedIndex < _observations.Length && _observations[observedIndex].Name == outcome.Name;
            if (observed)
            {
                observedIndex++;
            }

            var kind = outcome.Successes is null && outcome.Counts is null && outcome.Categories is null
                && outcome.Multinomial is null && outcome.AnswerLabels is null
                ? LikelihoodKind.Density : LikelihoodKind.Probability;
            var rows = seed.HasValue
                ? new SimulationRows(outcome.Trials, outcome.Offset, laws[i].GroupSlots != 0, observed, kind)
                {
                    Answers = outcome.AnswerLabels,
                }
                : null;
            if (reduction is not null)
            {
                if (outcome.Name == reduction.Name)
                {
                    selected = i;
                    selectedRows = rows;
                }

                continue;
            }

            variables[outputCount + i] = new VariableDraws(source.Chains, source.Draws, outcome.Name,
                dimensions[i].Length, dimensions[i], null, !seed.HasValue)
            {
                Simulation = rows,
                // Only counts by category have both trial totals and several values per row.
                CategoryTrials = dimensions[i].RowLength > 1 ? outcome.Trials : null,
            };
        }

        if (reduction is not null)
        {
            if (selectedRows is null)
            {
                throw new InvalidOperationException($"No simulated response named '{reduction.Name}'.");
            }

            reduction.Initialize(source, seed!.Value, _outcomes[selected], selectedRows, cancellationToken);
        }

        var groupCount = laws.Length == 0 ? 0 : laws.Max(law => law.GroupSlots);
        groupSeed ??= seed;
        if (groupCount != 0 && groupSeed is null)
        {
            throw new InvalidOperationException(
                "Use PredictExpectedResponseWithNewGroups or Simulate with a seed for unseen groups.");
        }

        // Stream selection belongs to the declaration even if all its keys happen to be fitted.
        var drawNoise = seed.HasValue && _outcomes.Any(outcome => outcome.UseDrawStream);
        var innovations = new double[groupCount];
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
                    reduction?.MarkExcluded(chain, draw);
                    foreach (var variable in variables)
                    {
                        variable.MarkExcluded(chain, draw);
                    }

                    continue;
                }

                // New groups and the outcomes that use them have streams of the joint draw. Appending an outcome or skipping
                // a draw does not change their other values. All other outcomes share the stream of the chain.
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
                        var destination = position.AsSpan(offset, variable.CoordinateCount);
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
                    var values = buffer.AsSpan(0, dimensions[i].Length);
                    var noise = _outcomes[i].UseDrawStream ? future : rng;
                    laws[i].Generate(position, workspace, values, noise, chain, draw, innovations);
                    if (noise is not null && _outcomes[i].Distribution is { } distribution)
                    {
                        for (var row = 0; row < values.Length; row++)
                        {
                            var support = distribution.SupportAt(row);
                            values[row] = VariableDraws.FromCoordinate(values[row], support.Transform, support.Bounds);
                        }
                    }

                    if (reduction is null)
                    {
                        variables[outputCount + i].Store(chain, draw, values, ParameterTransform.Identity);
                        continue;
                    }

                    // Generate and validate every outcome, including unrelated ones. Only storage changes.
                    for (var j = 0; j < values.Length; j++)
                    {
                        if (!double.IsFinite(values[j]))
                        {
                            throw new ArithmeticException($"Invalid '{_outcomes[i].Name}' at chain {chain}, draw {draw}, element {j}.");
                        }
                    }

                    if (i == selected)
                    {
                        reduction.Store(chain, draw, values, cancellationToken);
                    }
                }
            }
        }

        return variables;
    }

    // A prior can depend on an omitted population variable even when the sampled effect
    // suffices for prediction. Bind only inputs used by the requested forward calculations.
    private (VariableDraws Variable, int Offset, bool Fitted)[] BindUpdate(ParameterDraws source,
        UpdatePlan plan, Law[] laws, bool includeOutputs)
    {
        var needed = laws.SelectMany(law => law.InputOffsets).ToHashSet();
        if (includeOutputs)
        {
            needed.UnionWith(_outputSteps.Where(s => s.Node.Operation is Operation.Parameter or Operation.Fitted).Select(s => s.Node.Offset));
        }

        var slots = plan.Inputs.Select(x => (x.Variable.Name, x.Offset, Origin: (object?)x.Variable.Origin))
            .Concat(plan.Parameters.Select(x => (x.Name, x.Offset, Origin: (object?)null)));
        var result = new List<(VariableDraws, int, bool)>();
        foreach (var (name, offset, origin) in slots)
        {
            if (!needed.Contains(offset))
            {
                continue;
            }

            var variable = source.FindVariable(name);
            if (variable is null || origin is not null && variable.Origin != origin)
            {
                throw new ArgumentException($"Retain '{name}' for prediction.", nameof(source));
            }

            result.Add((variable, offset, origin is not null));
        }

        return [.. result];
    }

    private void RestorePosition(VariableDraws[] inputs, Span<double> position, int chain, int draw)
    {
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i].RestorePosition(chain, draw, position.Slice(Parameters[i].Offset, Parameters[i].Length));
        }
    }

    // Prior draws have no fit. A file preserves sampler statistics but no in-memory density identity.
    private bool HasDifferentFittedDensity(ParameterDraws source) =>
        source.GetOriginalFit()?.DensityId is { } fittedDensity && fittedDensity != DensityId;

    private VariableDraws[] Bind(ParameterDraws source, CancellationToken token = default)
    {
        if (source.Import is not null)
        {
            throw new ArgumentException("The draws come from another program, whose file does not say which variables are the " +
                "parameters of a model. Read them by name in BeginUpdate instead.", nameof(source));
        }

        var inputs = new VariableDraws[Parameters.Count];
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

            inputs[i] = source.FindVariable(block.Name)
                ?? throw new ArgumentException($"The draws omit '{block.Name}'.", nameof(source));
        }

        if (source.IsReloaded)
        {
            if (Parameters.Count < source.KnownParameterCount)
            {
                var extra = PlanText.Escape(source.Parameters[Parameters.Count].Name);
                throw Mismatch($"The file has the parameter '{extra}', and the model does not.");
            }

            CheckSavedResponses(source);
            CheckSavedOutputs(source, inputs, token);
        }

        return inputs;
    }

    // Runs every step of a forward plan. It does not check that the values are finite.
    private static void Run(Step[] plan, ReadOnlySpan<double> position, Span<double> workspace)
    {
        foreach (var step in plan)
        {
            step.Forward(position, workspace, workspace.Slice(step.Start, step.Node.Length));
        }
    }

    internal static void AllocateOutputs(IReadOnlyList<NamedOutput> outputs, VariableDraws[] variables, int start,
        int chains, int draws)
    {
        for (var i = 0; i < outputs.Count; i++)
        {
            var output = outputs[i];
            variables[start + i] = new VariableDraws(chains, draws, output.Name, output.Expression.Length,
                output.Dimension, output.Schema, true)
            {
                EffectColumn = output.EffectColumn,
            };
        }
    }

    // Throws if the distribution of continuous observations has an input that is not finite, or that it does not accept.
    // The offsets locate the inputs of all the distributions in turn.
    private static void CheckInputs(ObservedFactor[] factors, ReadOnlySpan<double> workspace, ReadOnlySpan<int> offsets,
        int chain, int draw)
    {
        foreach (var observed in factors)
        {
            var distribution = observed.Continuous!;
            var inputs = new double[distribution.Inputs.Length];
            for (var j = 0; j < inputs.Length; j++)
            {
                if (!Numerics.VectorKernels.AllFinite(workspace.Slice(offsets[j], distribution.Inputs[j].Length)))
                {
                    throw new ArithmeticException($"Invalid '{observed.Name}' at chain {chain}, draw {draw}.");
                }
            }

            for (var row = 0; row < observed.Data.Length; row++)
            {
                ReadInputs(distribution.Inputs, workspace, offsets, inputs, row);
                if (!distribution.Accepts(inputs))
                {
                    throw Refused(distribution.InputName, observed.Name, chain, draw, row);
                }
            }

            offsets = offsets[inputs.Length..];
        }
    }

    // Copies the inputs of one row.
    private static void ReadInputs(Expr[] expressions, ReadOnlySpan<double> workspace, ReadOnlySpan<int> offsets,
        Span<double> inputs, int row)
    {
        for (var j = 0; j < inputs.Length; j++)
        {
            inputs[j] = workspace[offsets[j] + (expressions[j].Length == 1 ? 0 : row)];
        }
    }

    private static ArithmeticException Refused(string input, string name, int chain, int draw, int row) =>
        new($"Invalid {input} for '{name}' at chain {chain}, draw {draw}, row {row}.");

    private readonly record struct PriorSampler(Law? Law = null, double[]? Partials = null, Law[]? Columns = null,
        InducedPrior? Induced = null)
    {
        // Gives all the priors one plan and returns the length of its workspace. Each draw must then use every one of them, in order.
        internal static int Compile(PriorSampler[] samplers) => CompiledModel.Law.Compile(
            [.. samplers.SelectMany(sampler => sampler.Law is { } law ? [law] : sampler.Columns ?? [])]);
    }

    private static PriorSampler PriorLaw(ModelParameter block, ParameterPrior prior)
    {
        if (prior.PartialShapes is { } shapes)
        {
            return new PriorSampler(Partials: shapes);
        }

        if (prior.Induced is { } induced)
        {
            return new PriorSampler(Induced: induced);
        }

        if (prior.Columns is { } columns)
        {
            var laws = new Law[columns.Length];
            for (var i = 0; i < laws.Length; i++)
            {
                var column = columns[i];
                laws[i] = new Law(new($"{block.Name}[{i}]", 1, column.Mean, Distribution: column), draws: true);
            }

            return new PriorSampler(Columns: laws);
        }

        var distribution = prior.Distribution ?? throw new InvalidOperationException($"Missing prior for '{block.Name}'.");
        return new PriorSampler(new Law(
            new(block.Name, block.Length, distribution.Mean, Distribution: distribution), draws: true));
    }

    private static void DrawPrior(ModelParameter block, PriorSampler law, VariableDraws variable, double[] position,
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
        else if (law.Induced is { } induced)
        {
            induced.Draw(values, rng);
        }
        else if (law.Columns is { } columns)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                columns[j].Generate(position, workspace, values.Slice(j, 1), rng, chain, draw);
            }
        }
        else
        {
            law.Law!.Generate(position, workspace, values, rng, chain, draw);
        }

        variable.Store(chain, draw, values, block.Transform, block.Bounds);
    }

    // Draws one outcome, or gives its mean. It never evaluates the likelihood or allocates gradient storage.
    // For a continuous distribution the random values are unconstrained coordinates.
    private sealed class Law
    {
        private readonly OutcomeSpec _spec;
        private readonly Expr[] _roots;
        private readonly double[] _inputs;

        // The position of the mean among the roots, or null for random values. Category counts have no root for it.
        private readonly int? _mean;

        // Compile sets these fields.
        private ArraySegment<Step> _plan;
        private int[] _offsets = [];
        private int _scratch;

        internal Law(OutcomeSpec spec, bool draws)
        {
            // Only a distribution from the caller can lack one of these. Category means use the shapes or probabilities.
            var canDraw = spec.Distribution?.CanDraw ?? spec.Counts?.CanDraw ?? true;
            if (spec.ScoresOnly || !(draws ? canDraw : HasMean(spec)))
            {
                var missing = draws ? "a draw function" : "a mean";
                var name = spec.Distribution?.Name ?? spec.Counts?.Name ?? "Custom";
                throw new InvalidOperationException($"'{name}' for '{spec.Name}' needs {missing}.");
            }

            _spec = spec;
            _inputs = new double[spec.Inputs.Length];
            // A random value needs no mean, which can overflow on its own. The mean of a built-in count must fit an integer.
            // Only compile the process hyperparameters, never its observed residuals.
            var inputs = spec.Inputs;
            if (spec.Multinomial is { } multinomial)
            {
                inputs = [multinomial.Probabilities];
            }
            else if (spec.Multivariate is { } normal)
            {
                inputs = [normal.Mean, normal.Parameters];
            }
            else if (spec.ProcessTerms?.Right is { } parameters)
            {
                inputs = [spec.Mean!, parameters];
            }
            else if (spec.Mean is { } mean && (!draws || spec.Counts is { ChecksMean: true }))
            {
                inputs = [.. inputs, mean];
            }

            _roots = inputs;
            // Category counts and named answers calculate their expected values from the distribution inputs.
            _mean = draws || spec.Categories is not null || spec.Multinomial is not null || spec.AnswerLabels is not null ? null
                : spec.Multivariate is not null || spec.ProcessTerms is not null ? 0 : inputs.Length - 1;
        }

        internal static bool HasMean(OutcomeSpec spec) =>
            !spec.ScoresOnly && (spec.Mean is not null || spec is { Distribution: null, Counts: null });

        /// <summary>The number of new-group values that the outcome can read, or zero if it reads none.</summary>
        internal int GroupSlots { get; private set; }

        internal IEnumerable<int> InputOffsets =>
            _plan.Where(s => s.Node.Operation is Operation.Parameter or Operation.Fitted).Select(s => s.Node.Offset);

        // Gives all the outcomes one plan and returns the length of its workspace. Each step belongs to the first outcome
        // that needs it and runs just before that outcome. A shared calculation then runs once per draw, a prior reads
        // only the parameters drawn before it. An error names the first outcome that needs the rejected value, even if only
        // a later outcome has no use for it, such as the logarithm of zero.
        internal static int Compile(Law[] laws)
        {
            // The plan calculates the last root first.
            var roots = new List<Expr>();
            foreach (var law in laws.Reverse())
            {
                roots.AddRange(law._roots);
            }

            var steps = CompileSteps([.. roots], out var size, out _, out var offsets);
            var (first, end) = (0, offsets.Length);
            foreach (var law in laws)
            {
                var start = end - law._roots.Length;
                law._offsets = offsets[start..end];
                end = start;

                var last = law._offsets.DefaultIfEmpty(-1).Max();
                var next = first;
                while (next < steps.Length && steps[next].Start <= last)
                {
                    next++;
                }

                law._plan = new ArraySegment<Step>(steps, first, next - first);
                first = next;
                law._scratch = size;
                // Each declaration of an outcome makes its own step for its new groups, so no earlier outcome can own it.
                law.GroupSlots = law._plan.Where(step => step.Node.Operation == Operation.PredictiveNormal)
                    .Select(step => step.Node.Indices!.Max() + 1).DefaultIfEmpty().Max();
            }

            return checked(size + laws.Select(law => law.ScratchLength).DefaultIfEmpty().Max());
        }

        private int ScratchLength => _spec.ProcessTerms?.Process?.WorkspaceLength ?? _spec.Multivariate?.WorkspaceLength ?? 0;

        internal void Generate(ReadOnlySpan<double> position, Span<double> workspace, Span<double> values,
            IRandomSource? rng, int chain, int draw, ReadOnlySpan<double> innovations = default)
        {
            // After a rejected value, go on only as far as the mean, to find out whether it is finite.
            var end = _mean is { } index ? _offsets[index] : 0;
            Expr? rejected = null;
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

                if (rejected is null && !IsAccepted(output, step.AllowsLogOfZero))
                {
                    rejected = step.Node;
                }

                if (rejected is not null && (step.Start >= end || rejected.Process is not null))
                {
                    throw Rejected(rejected, workspace, chain, draw);
                }
            }

            if (_spec.Multivariate is { } normal)
            {
                if (!normal.Generate(workspace.Slice(_offsets[0], normal.Mean.Length),
                    workspace.Slice(_offsets[1], normal.Parameters.Length), workspace.Slice(_scratch, normal.WorkspaceLength),
                    values, rng))
                {
                    throw Refused("covariance", _spec.Name, chain, draw, 0);
                }

                return;
            }

            if (_spec.ProcessTerms?.Process is { } process)
            {
                var mean = workspace.Slice(_offsets[0], _spec.Mean!.Length);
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
                    process.Generate(workspace.Slice(_offsets[1], 3), workspace.Slice(_scratch, process.WorkspaceLength),
                        values, rng, chain, draw);
                }

                return;
            }

            if (_spec.Distribution is { } distribution)
            {
                GenerateReal(distribution, workspace, values, rng, chain, draw);
                return;
            }

            if (_spec.Successes is { } successes)
            {
                GenerateSuccesses(successes, _spec.Trials!, workspace, values, rng, chain, draw);
                return;
            }

            if (_spec.Multinomial is { } multinomial)
            {
                var probabilities = workspace.Slice(_offsets[0], multinomial.Probabilities.Length);
                if (!multinomial.TryGenerate(probabilities, _spec.Trials!, values, rng, out var invalidRow))
                {
                    throw Refused("probabilities", _spec.Name, chain, draw, invalidRow);
                }

                return;
            }

            if (_spec.Categories is not null)
            {
                var trials = _spec.Trials!;
                for (var i = 0; i < trials.Length; i++)
                {
                    ReadInputs(_spec.Inputs, workspace, _offsets, _inputs, i);
                    var row = values.Slice(i * _inputs.Length, _inputs.Length);
                    if (!DirichletMultinomial.TryGenerate(_inputs, trials[i], row, rng))
                    {
                        throw Refused("shape", _spec.Name, chain, draw, i);
                    }
                }

                return;
            }

            if (_spec.Categorical is not null)
            {
                var columns = _spec.Inputs.Length + 1;
                var rows = _spec.Trials?.Length ?? _spec.Length;
                for (var i = 0; i < rows; i++)
                {
                    var row = new CategoricalRow(workspace, _spec.Inputs, _offsets, i);
                    if (_spec.Trials is { } trials)
                    {
                        row.GenerateCounts(trials[i], values.Slice(i * columns, columns), rng);
                    }
                    else if (rng is null)
                    {
                        row.Probabilities(values.Slice(i * columns, columns));
                    }
                    else
                    {
                        values[i] = row.Draw(rng.NextDouble());
                    }
                }

                return;
            }

            if (_spec.Answers is { } answers)
            {
                GenerateAnswers(answers, workspace, values, rng);
                return;
            }

            GenerateCounts(_spec.Counts!, workspace, values, rng, chain, draw);
        }

        // Explains why the plan stopped. A response can have valid inputs and no mean, such as a Student t response with one
        // degree of freedom.
        private ArithmeticException Rejected(Expr node, ReadOnlySpan<double> workspace, int chain, int draw)
        {
            if (node.Process is { } process)
            {
                return new($"{process.FailureMessage} Failed at chain {chain}, draw {draw}.");
            }

            var hasNoMean = _mean is { } mean
                && !Numerics.VectorKernels.AllFinite(workspace.Slice(_offsets[mean], _roots[mean].Length));
            return new(hasNoMean
                ? $"The mean of '{_spec.Name}' does not exist or is not finite at chain {chain}, draw {draw}.{WhyNoMean(workspace)}"
                : $"Invalid '{_spec.Name}' at chain {chain}, draw {draw}.");
        }

        // Some distributions know which inputs give no mean. A mean can also exist and overflow, so this reads the first row
        // that failed.
        private string WhyNoMean(ReadOnlySpan<double> workspace)
        {
            if (_spec.Distribution is not { } distribution || _mean is not { } mean)
            {
                return "";
            }

            var row = 0;
            while (double.IsFinite(workspace[_offsets[mean] + row]))
            {
                row++;
            }

            ReadInputs(distribution.Inputs, workspace, _offsets, _inputs, row);
            return distribution.WhyNoMean(_inputs) is { } reason ? $" {reason}" : "";
        }

        // The plan has refused any predictor that is not finite and any thresholds that do not increase.
        private void GenerateAnswers(OrderedLogistic distribution, ReadOnlySpan<double> workspace, Span<double> values,
            IRandomSource? rng)
        {
            var predictor = workspace.Slice(_offsets[0], distribution.Predictor.Length);
            var thresholds = workspace.Slice(_offsets[1], distribution.Thresholds.Values.Length);
            for (var i = 0; i < _spec.Length; i++)
            {
                var x = predictor[predictor.Length == 1 ? 0 : i];
                if (rng is null)
                {
                    distribution.Probabilities(x, thresholds, i,
                        values.Slice(i * distribution.AnswerCount, distribution.AnswerCount));
                }
                else
                {
                    values[i] = distribution.Draw(x, thresholds, i, rng);
                }
            }
        }

        private void GenerateReal(RealDistribution distribution, ReadOnlySpan<double> workspace, Span<double> values,
            IRandomSource? rng, int chain, int draw)
        {
            for (var i = 0; i < values.Length; i++)
            {
                ReadInputs(_spec.Inputs, workspace, _offsets, _inputs, i);
                if (!distribution.Accepts(_inputs))
                {
                    throw Refused(distribution.InputName, _spec.Name, chain, draw, i);
                }

                values[i] = rng is null ? Mean(workspace, i) : distribution.DrawAt(_inputs, rng, i);
            }
        }

        private void GenerateSuccesses(SuccessDistribution distribution, int[] trials, ReadOnlySpan<double> workspace,
            Span<double> values, IRandomSource? rng, int chain, int draw)
        {
            for (var i = 0; i < values.Length; i++)
            {
                ReadInputs(_spec.Inputs, workspace, _offsets, _inputs, i);
                if (!distribution.Accepts(_inputs))
                {
                    throw Refused(distribution.InputName, _spec.Name, chain, draw, i);
                }

                values[i] = rng is null ? Mean(workspace, i) * trials[i] : distribution.Draw(_inputs, trials[i], rng);
            }
        }

        private void GenerateCounts(CountDistribution distribution, ReadOnlySpan<double> workspace, Span<double> values,
            IRandomSource? rng, int chain, int draw)
        {
            for (var i = 0; i < values.Length; i++)
            {
                ReadInputs(_spec.Inputs, workspace, _offsets, _inputs, i);
                if (!distribution.Accepts(_inputs))
                {
                    throw Refused(distribution.InputName, _spec.Name, chain, draw, i);
                }

                if (rng is null)
                {
                    values[i] = Mean(workspace, i);
                    continue;
                }

                if (distribution.ChecksMean && Mean(workspace, i) > int.MaxValue)
                {
                    throw new OverflowException(
                        $"{distribution.Name} mean too large for '{_spec.Name}' at chain {chain}, draw {draw}, row {i}.");
                }

                values[i] = distribution.Draw(_inputs, rng);
            }
        }

        // The mean comes after the inputs of the distribution.
        private double Mean(ReadOnlySpan<double> workspace, int row) =>
            workspace[_offsets[^1] + (_spec.Mean!.Length == 1 ? 0 : row)];
    }
}
