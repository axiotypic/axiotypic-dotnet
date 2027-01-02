// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Runs the No-U-Turn Sampler (NUTS) with separate random streams and warm-up for each chain.</summary>
/// <remarks>
/// At each transition the sampler draws a momentum and follows a path guided by the gradient of the log
/// density. It extends the path in stages, looking for a turn back toward earlier points. It selects a state
/// along the path for the next draw. A numerical failure or the depth limit can also stop expansion.
/// <para>
/// Use <see cref="Model.Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/> for draws on the scales used in the model. This lower-level interface
/// works directly with the unrestricted coordinates of an <see cref="ILogDensity"/>.
/// </para>
/// <see href="https://jmlr.org/papers/v15/hoffman14a.html">Hoffman and Gelman (2014)</see> introduced the No-U-Turn
/// Sampler. <see cref="NutsTrajectory"/> and <see cref="NutsWarmup"/> name the parts of the sources that they follow.
/// </remarks>
public static class NutsSampler
{
    internal const int StartTries = 100;
    private const double StartRadius = 2;

    /// <summary>Samples unconstrained positions, ordered by chain index and then by transition.</summary>
    /// <remarks>
    /// The target must support concurrent evaluation when using multiple workers. A compiled model does.
    /// Provide one starting vector per chain, which is used exactly as given, or omit them to start each chain at its
    /// own random point. Every coordinate is then uniform between −2 and 2, and the seed and the chain index fix the
    /// point. If the log density or its gradient is not finite there, the chain tries another. After 100 tries an
    /// <see cref="ArgumentException"/> names the chain and says which of the two was not finite.
    /// No warm-up draws are saved.
    /// Cancellation or failure stops every chain before its next leapfrog step, without returning partial
    /// chains. An invalid setting or starting position throws directly. A failure while a chain runs, such
    /// as an exception from the target, arrives inside an <see cref="AggregateException"/>, even with one chain.
    /// </remarks>
    /// <exception cref="ArgumentException">A setting or a starting vector is invalid, or a chain found no valid start.</exception>
    /// <exception cref="InvalidOperationException">In a compiled model, direct gathers in the density omit an
    /// element of a free vector with no other use in the density.</exception>
    public static NutsSample Sample(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions = null, CancellationToken cancellationToken = default) =>
        SampleCore(target, options, initialPositions, null, MassAdaptationMode.Position, cancellationToken);

    /// <summary>Samples with a private record of initialization, streams and adaptation, including rejected starts.</summary>
    /// <remarks>
    /// Copies supplied positions. Invalid settings and malformed vectors throw before initialization. A rejected start
    /// or an exception from the target, at a start or in a chain, returns a failed run without draws. Cancellation throws
    /// without returning partial chains.
    /// </remarks>
    /// <exception cref="ArgumentException">A setting or a starting vector is invalid.</exception>
    /// <exception cref="InvalidOperationException">In a compiled model, direct gathers in the density omit an
    /// element of a free vector with no other use in the density.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
#pragma warning disable RS0027 // The monitor overload requires all five arguments, so no existing call can select it.
    public static SamplingRun SampleRecorded(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions = null, CancellationToken cancellationToken = default) =>
        SampleRecordedCore(target, options, initialPositions, MassAdaptationMode.Position, cancellationToken);
#pragma warning restore RS0027

    /// <summary>Records a run and reports each chain's phase and counts to a fresh monitor.</summary>
    /// <remarks>
    /// Pass null for random starts or one vector per chain. The sampler copies supplied positions on entry.
    /// The caller schedules the work and must keep the target available until the call ends. The monitor stays
    /// out of the record and replay. A rejected start or an exception from the target returns a failed run without draws.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The target, options or monitor is null.</exception>
    /// <exception cref="ArgumentException">The chain counts differ, or settings or starting vectors are invalid.</exception>
    /// <exception cref="InvalidOperationException">Another call already used this monitor. In a compiled model, direct
    /// gathers in the density omit an element of a free vector with no other use in the density.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run. No partial draws are returned.</exception>
    public static SamplingRun SampleRecorded(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions, SamplingProgress progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(progress);
        BeginMonitor(progress, options);
        return RunMonitored(target, options, progress.Monitor, initialPositions, cancellationToken);
    }

    /// <summary>Records a run whose chains start at values on the scales of the model.</summary>
    /// <remarks>
    /// The record holds the start of each chain on the scale of the sampler. <see cref="CompiledModel.Sample(NutsOptions,
    /// ReadOnlySpan{IReadOnlyDictionary{string, double[]}}, CancellationToken)"/> describes the starting values. Values that
    /// do not fit the model throw before the run begins. A rejected start or an exception from the target returns a failed run
    /// without draws.
    /// </remarks>
    /// <param name="target">The model that has the parameters.</param>
    /// <param name="options">The seed, number of chains and settings for each chain.</param>
    /// <param name="startingValues">One set of values for all chains, or one per chain.</param>
    /// <param name="progress">A new monitor for the counts of each chain, or null.</param>
    /// <param name="cancellationToken">Cancels the run without returning partial chains.</param>
    /// <exception cref="ArgumentNullException">The target or the options are null.</exception>
    /// <exception cref="ArgumentException">A setting or a starting value is invalid, or the monitor has another number of chains.</exception>
    /// <exception cref="InvalidOperationException">Another call already used this monitor, or direct gathers in the density omit an
    /// element of a free vector with no other use in the density.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // A null or an empty list by position keeps the meaning that it had before.
    public static SamplingRun SampleRecorded(CompiledModel target, NutsOptions options,
        ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues, SamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        var starts = target.ToPositions(startingValues, options.Chains);
        if (progress is null)
        {
            return SampleRecordedCore(target, options, starts, MassAdaptationMode.Position, cancellationToken, drawMissing: true);
        }

        BeginMonitor(progress, options);
        return RunMonitored(target, options, progress.Monitor, starts, cancellationToken, drawMissing: true);
    }

    internal static NutsSample SampleFromValues(CompiledModel target, NutsOptions options,
        ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        return SampleCore(target, options, target.ToPositions(startingValues, options.Chains), null, MassAdaptationMode.Position,
            cancellationToken, drawMissing: true);
    }

    // NaN in a position stands for a coordinate that the caller did not set. The positions are in the model's form.
    internal static NutsSample SampleChanged(SamplerCoordinates target, NutsOptions options, IReadOnlyList<double[]>? starts,
        CancellationToken cancellationToken) =>
        SampleCore(target, options, starts, null, MassAdaptationMode.Position, cancellationToken, drawMissing: true);

    private static void BeginMonitor(SamplingProgress progress, NutsOptions options)
    {
        if (progress.Monitor.ChainCount != options.Chains)
        {
            throw new ArgumentException("Supply a monitor with one entry per chain.", nameof(progress));
        }

        // A run with a wrong setting must not use up the monitor.
        options.Check(nameof(options));
        progress.Monitor.Begin();
    }

    // The internal trial also tracks provisional agreement for one coordinate.
    internal static SamplingRun SampleMonitored(ILogDensity target, NutsOptions options, NutsProgress progress,
        IReadOnlyList<double[]>? initialPositions = null, CancellationToken cancellationToken = default)
    {
        progress.Begin(options.Chains, target.CoordinateCount);
        return RunMonitored(target, options, progress, initialPositions, cancellationToken);
    }

    private static SamplingRun RunMonitored(ILogDensity target, NutsOptions options, NutsProgress progress,
        IReadOnlyList<double[]>? initialPositions, CancellationToken cancellationToken, bool drawMissing = false)
    {
        var status = SamplingStatus.Failed;
        try
        {
            var run = SampleRecordedCore(target, options, initialPositions, MassAdaptationMode.Position,
                cancellationToken, progress: progress, drawMissing: drawMissing);
            status = run.Succeeded ? SamplingStatus.Completed : SamplingStatus.Failed;
            return run;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            status = SamplingStatus.Canceled;
            throw;
        }
        finally
        {
            progress.Finish(status);
        }
    }

    internal static SamplingRun SampleRecordedCore(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions, MassAdaptationMode mode, CancellationToken cancellationToken,
        StepFactory? optimizer = null, NutsProgress? progress = null, bool drawMissing = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        var capture = new SamplingCapture();
        NutsSample sample;
        try
        {
            sample = SampleCore(target, options, initialPositions, capture, mode, cancellationToken, optimizer, progress,
                drawMissing);
        }
        catch (Exception error) when (capture.Started)
        {
            // Setup is over, so the error comes from a start or a chain. A target can throw any type of exception, even
            // one that reports a cancellation of its own work. Only the caller's token cancels the run.
            cancellationToken.ThrowIfCancellationRequested();
            return new(capture.Finish(options, succeeded: false), null, error);
        }

        sample.Record = capture.Finish(options, succeeded: true);
        return new(sample.Record, sample, null);
    }

    // With drawMissing, NaN stands for a coordinate that the caller did not set. The sampler draws it.
    private static NutsSample SampleCore(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions, SamplingCapture? capture, MassAdaptationMode mode,
        CancellationToken cancellationToken, StepFactory? optimizer = null, NutsProgress? progress = null,
        bool drawMissing = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        if (initialPositions is not null && initialPositions.Count != options.Chains)
        {
            throw new ArgumentException("Supply one initial position per chain.", nameof(initialPositions));
        }

        var parallel = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };
        cancellationToken.ThrowIfCancellationRequested();
        var changed = target as SamplerCoordinates;
        var compiled = changed?.Model ?? target as CompiledModel;
        compiled?.CheckFreeVectors();

        var limit = options.MaxDegreeOfParallelism == -1 ? Environment.ProcessorCount : options.MaxDegreeOfParallelism;
        var spare = limit > 1 && target is ISharedLogDensity { RepaysWorkers: true } shared
            ? new SpareWorkerTarget(shared, limit) : null;
        var integrator = new LeapfrogIntegrator(spare ?? target);
        var coordinates = integrator.CoordinateCount;
        if ((long)options.Draws * coordinates > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException($"{nameof(options)}.{nameof(options.Draws)}", options.Draws,
                $"One array cannot hold the draws of a chain with {coordinates} coordinates.");
        }

        var length = options.Draws * coordinates;
        var supplied = initialPositions is null ? [] : CopyStarts(initialPositions, coordinates, drawMissing);
        capture?.Begin(options.Chains, limit, coordinates, supplied);
        var starts = new LeapfrogState[options.Chains];
        var streams = new Philox[options.Chains];
        for (var i = 0; i < starts.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            streams[i] = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i);
            starts[i] = supplied.IsEmpty || HasMissing(supplied[i])
                ? DrawStart(target, integrator, streams[i], supplied.IsEmpty ? [] : supplied[i], i, capture, cancellationToken)
                : StartAt(target, integrator, supplied[i], i, capture, drawMissing ? "startingValues" : nameof(initialPositions));
        }

        spare?.Start(options.Chains);
        var chains = new NutsChain[options.Chains];
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Parallel.For(0, chains.Length, parallel, i =>
        {
            try
            {
                chains[i] = SampleChain(i, stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // Without a request from the caller, another chain failed and the loop reports its exception.
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                stop.Cancel();
                throw;
            }
            finally
            {
                spare?.Finish();
            }
        });

        return new NutsSample(options, coordinates, chains, compiled);

        NutsChain SampleChain(int i, CancellationToken token)
        {
            // A random start has already taken the first values of this stream.
            var rng = streams[i];
            var writer = progress?[i];
            writer?.Starting();
            var warm = NutsWarmup.RunChain(starts[i], rng, options, mode, out _, token, optimizer,
                writer: writer);

            // Record it now, because a later transition can fail.
            var learned = warm.ToRecord();
            capture?.Adapted(i, learned);
            writer?.Sampling(warm);
            var state = warm.State;
            var values = new double[length];
            var diagnostics = new NutsDrawDiagnostics[options.Draws];
            var workspace = new NutsWorkspace(warm.Trajectory.Integrator, options.MaxDepth);
            for (var draw = 0; draw < options.Draws; draw++)
            {
                var next = warm.Trajectory.Transition(state, rng, workspace, token);
                state = next.State;
                var position = values.AsSpan(draw * coordinates, coordinates);
                state.Position.CopyTo(position);
                // Keep each draw and its log density in the form that the model declares.
                var logDensity = changed is null ? state.LogDensity : state.LogDensity - changed.ToModel(position);
                diagnostics[draw] = new(logDensity, state.Hamiltonian, next.Termination, next.Depth,
                    next.LeapfrogSteps, next.MeanAcceptance, next.MaximumEnergyIncrease);
                writer?.Retain(state.Position, next.Termination, draw == options.Draws - 1);
            }

            return new NutsChain(i, values, diagnostics, warm, learned);
        }
    }

    // Checks every vector before the first evaluation. The copy keeps the record true if the caller changes a vector.
    private static ImmutableArray<ImmutableArray<double>> CopyStarts(IReadOnlyList<double[]> initialPositions, int coordinates,
        bool drawMissing)
    {
        var supplied = ImmutableArray.CreateBuilder<ImmutableArray<double>>(initialPositions.Count);
        for (var i = 0; i < initialPositions.Count; i++)
        {
            var position = initialPositions[i];
            if (position is null || position.Length != coordinates || (!drawMissing && !Numerics.VectorKernels.AllFinite(position)))
            {
                throw new ArgumentException($"Chain {i} needs a finite starting value for each of the {coordinates} coordinates.",
                    nameof(initialPositions));
            }

            supplied.Add([.. position]);
        }

        return supplied.MoveToImmutable();
    }

    private static LeapfrogState StartAt(ILogDensity target, LeapfrogIntegrator integrator, ImmutableArray<double> position,
        int chain, SamplingCapture? capture, string parameterName)
    {
        var state = new LeapfrogState(integrator);
        double[] start = [.. position];
        (target as SamplerCoordinates)?.PlaceStart(start, position.AsSpan());
        var accepted = integrator.TryStart(state, start, new double[start.Length], out var rejection);
        capture?.Attempt(chain, position, accepted, rejection);
        return accepted ? state : throw new ArgumentException($"Chain {chain} cannot start at the supplied position. " +
            (rejection.Process?.FailureMessage ?? "The log density and its gradient must be finite there."), parameterName);
    }

    internal static bool HasMissing(ImmutableArray<double> supplied) => supplied.Any(double.IsNaN);

    // SamplingRecord.Load checks this versioned sequence without evaluating the target. A supplied coordinate uses up its
    // word too, so a value for one parameter does not move the random start of another.
    internal static double StartCoordinate(Philox rng, ImmutableArray<double> supplied, int coordinate)
    {
        var drawn = StartRadius * ((2 * rng.NextDouble()) - 1);
        return supplied.IsEmpty || double.IsNaN(supplied[coordinate]) ? drawn : supplied[coordinate];
    }

    internal static LeapfrogState DrawStart(ILogDensity target, LeapfrogIntegrator integrator, Philox rng, int chain,
        SamplingCapture? capture, CancellationToken cancellationToken) =>
        DrawStart(target, integrator, rng, [], chain, capture, cancellationToken);

    private static LeapfrogState DrawStart(ILogDensity target, LeapfrogIntegrator integrator, Philox rng,
        ImmutableArray<double> supplied, int chain, SamplingCapture? capture, CancellationToken cancellationToken)
    {
        var state = new LeapfrogState(integrator);
        var position = new double[integrator.CoordinateCount];
        var momentum = new double[position.Length];
        var badGradients = 0;
        GaussianProcessNode? process = null;
        for (var attempt = 0; attempt < StartTries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var j = 0; j < position.Length; j++)
            {
                position[j] = StartCoordinate(rng, supplied, j);
            }

            if (!supplied.IsEmpty)
            {
                (target as SamplerCoordinates)?.PlaceStart(position, supplied.AsSpan());
            }

            var accepted = integrator.TryStart(state, position, momentum, out var rejection);
            capture?.Attempt(chain, [.. position], accepted, rejection);
            if (accepted)
            {
                return state;
            }

            badGradients += rejection.FiniteDensity ? 1 : 0;
            process = rejection.Process ?? process;
        }

        var cause = badGradients switch
        {
            0 => "The log density was not finite at any of them.",
            StartTries => "The log density was finite at all of them, but its gradient was not.",
            _ => $"The log density was not finite at {StartTries - badGradients} of them. " +
                $"At the other {badGradients} it was finite, but its gradient was not.",
        };
        var detail = process is null ? "" : $" {process.FailureMessage}";
        throw new ArgumentException($"Chain {chain} found no valid starting point in {StartTries} tries. {cause}{detail} " +
            (supplied.IsEmpty ? "Check the model, or supply initial positions."
                : "Every try kept the starting values that you set. Check them and the model."), nameof(target));
    }
}
