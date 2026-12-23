// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Settings for independent NUTS chains. Counts are per chain.</summary>
public sealed record NutsOptions(ulong Seed)
{
    /// <summary>Gets the number of independent streams, indexed from zero.</summary>
    public int Chains { get; init; } = 4;
    /// <summary>Gets the number of discarded transitions.</summary>
    public int Warmup { get; init; } = 500;
    /// <summary>Gets the number of retained transitions.</summary>
    public int Draws { get; init; } = 1000;
    /// <summary>Whether to estimate a diagonal inverse mass when warm-up has at least 20 iterations.</summary>
    public bool AdaptMass { get; init; } = true;
    /// <summary>Gets the target mean acceptance for step-size adaptation.</summary>
    public double TargetAcceptance { get; init; } = 0.8;
    /// <summary>Gets the first step size. Null requests a one-step search.</summary>
    public double? InitialStepSize { get; init; }
    /// <summary>Gets the maximum tree depth.</summary>
    public int MaxDepth { get; init; } = 10;
    /// <summary>Gets the energy increase above which a trajectory counts as divergent.</summary>
    /// <remarks>This limit detects numerical failure. A value near one biases the draws, so keep the default.</remarks>
    public double MaxEnergyIncrease { get; init; } = 1000;
    /// <summary>Gets the worker limit. Use one for serial execution or −1 for the scheduler default.</summary>
    public int MaxDegreeOfParallelism { get; init; } = -1;
}

/// <summary>Runs NUTS with an independent random stream, warm-up and sampling state per chain.</summary>
public static class NutsSampler
{
    /// <summary>Samples unconstrained positions, ordered by chain index and then by transition.</summary>
    /// <remarks>
    /// The target must support concurrent evaluation when using multiple workers. A compiled model does.
    /// Provide one starting vector per chain or omit them to start at zero. No warm-up draws are saved.
    /// Cancellation or failure stops every chain before its next leapfrog step, without returning partial
    /// chains. An invalid setting or starting position throws directly. A failure while a chain runs, such
    /// as an exception from the target, arrives inside an <see cref="AggregateException"/>, even with one chain.
    /// </remarks>
    public static NutsSample Sample(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Chains);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Draws);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Warmup);
        if (options.TargetAcceptance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Target acceptance must lie between zero and one.");
        }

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
        var integrator = new LeapfrogIntegrator(target);
        _ = new NutsTrajectory(integrator, options.InitialStepSize ?? 1, options.MaxDepth, options.MaxEnergyIncrease);
        var length = checked(options.Draws * integrator.CoordinateCount);
        var starts = new LeapfrogState[options.Chains];
        var zero = new double[integrator.CoordinateCount];
        for (var i = 0; i < starts.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            starts[i] = integrator.CreateState(initialPositions is null ? zero : initialPositions[i], zero);
        }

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
        });

        return new NutsSample(options, integrator.CoordinateCount, chains, target as CompiledModel);

        NutsChain SampleChain(int i, CancellationToken token)
        {
            var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i);
            var warm = options.AdaptMass
                ? NutsWarmup.RunAdaptive(starts[i], rng, options.Warmup, options.TargetAcceptance,
                    options.InitialStepSize, options.MaxDepth, options.MaxEnergyIncrease, token)
                : NutsWarmup.Run(starts[i], rng, options.Warmup, options.TargetAcceptance,
                    options.InitialStepSize, options.MaxDepth, options.MaxEnergyIncrease, token);

            var state = warm.State;
            var values = new double[length];
            var diagnostics = new NutsDrawDiagnostics[options.Draws];
            for (var draw = 0; draw < options.Draws; draw++)
            {
                var next = warm.Trajectory.Transition(state, rng, token);
                state = next.State;
                state.Position.CopyTo(values.AsSpan(draw * integrator.CoordinateCount));
                diagnostics[draw] = new(state.LogDensity, next.Termination, next.Depth,
                    next.LeapfrogSteps, next.MeanAcceptance, next.MaximumEnergyIncrease);
            }

            return new NutsChain(i, values, diagnostics, warm);
        }
    }
}
