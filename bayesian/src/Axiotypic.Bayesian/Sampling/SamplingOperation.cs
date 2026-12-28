// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

// The F# trial exercises the same internal alternatives as the C# trial.
[assembly: InternalsVisibleTo("Axiotypic.Bayesian.FSharp.Tests")]

namespace Axiotypic.Bayesian.Sampling;

// The awaitable alternative for the recorded sampling comparison. Only the sampler writes chain snapshots.
internal sealed class SamplingOperation
{
    private readonly NutsProgress _progress;

    private SamplingOperation(NutsProgress progress, Task<SamplingRun> completion) =>
        (_progress, Completion) = (progress, completion);

    internal Task<SamplingRun> Completion { get; }

    internal ProgressSnapshot ReadProgress() => _progress.Read();

    internal static SamplingOperation Start(ILogDensity target, NutsOptions options,
        IReadOnlyList<double[]>? initialPositions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        var progress = new NutsProgress(options.Chains);
        if (cancellationToken.IsCancellationRequested)
        {
            progress.Finish(ProgressStatus.Canceled);
            return new(progress, Task.FromCanceled<SamplingRun>(cancellationToken));
        }

        // The sampler takes its own copy on entry. A caller can reuse the originals before that happens.
        double[][]? starts = null;
        if (initialPositions is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(initialPositions.Count, options.Chains, nameof(initialPositions));
            starts = new double[options.Chains][];
            for (var i = 0; i < starts.Length; i++)
            {
                var row = initialPositions[i] ?? throw new ArgumentException("Supply a position per chain.", nameof(initialPositions));
                starts[i] = (double[])row.Clone();
            }
        }

        return new(progress, RunAsync());

        async Task<SamplingRun> RunAsync()
        {
            try
            {
                return await Task.Run(() => NutsSampler.SampleMonitored(target, options, progress, starts, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // If the queue skipped the delegate, the sampler never had a chance to set the final status.
                progress.Finish(ProgressStatus.Canceled);
                throw;
            }
        }
    }
}
