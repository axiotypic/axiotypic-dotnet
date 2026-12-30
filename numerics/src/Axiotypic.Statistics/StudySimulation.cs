// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Plans a study by simulating it many times and analyzing each one as the real study will be.</summary>
/// <remarks>
/// <see cref="PlannedTTest"/> and <see cref="PlannedProportionTest"/> are faster and have no random error, so use them if they
/// fit. A simulation can also cover dropouts, groups with different standard deviations, repeated measurements and Bayesian
/// analyses.
/// </remarks>
public static class StudySimulation
{
    /// <summary>Simulates and analyzes the same number of studies for each size.</summary>
    /// <remarks>
    /// <para>
    /// Each study has random numbers of its own. They depend only on the seed, the size and the number of the study. The number
    /// of workers and the other sizes therefore change no result. A second run with the same seed uses the same random numbers,
    /// even if you change the effect. That makes the difference between two plans more precise. Use another seed for an
    /// independent run.
    /// </para>
    /// <para>
    /// Study <c>i</c> draws from <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsStudySimulation, size, i)</c>. The
    /// first number is <see cref="StudyReplicate.AnalysisSeed"/>, and <paramref name="generate"/> gets the rest.
    /// </para>
    /// <para>
    /// If a study throws, the report keeps the exception and the other studies go on. The run never tries a study again with
    /// other random numbers. If the token is canceled, this method returns the results so far instead of throwing.
    /// </para>
    /// </remarks>
    /// <typeparam name="TData">The type of the data of a study.</typeparam>
    /// <typeparam name="TResult">The type that the analysis returns.</typeparam>
    /// <param name="sizes">The sizes to try, each one once. You decide what a size counts, such as the people in each group.</param>
    /// <param name="replicates">The number of studies of each size.</param>
    /// <param name="seed">The seed that repeats the run.</param>
    /// <param name="generate">
    /// Makes the data of a study from its size and its random numbers. Several threads call it at the same time, so it must not
    /// change anything that the calls share.
    /// </param>
    /// <param name="analyze">
    /// Analyzes the data as the real study will. Several threads call it at the same time. Let it use one worker, because the
    /// studies already share the workers. If one analysis takes long, pass the token on.
    /// </param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or −1 for no limit.</param>
    /// <param name="progress">A fresh monitor to read while the simulation runs, or null.</param>
    /// <param name="cancellationToken">Stops the run. Studies without a result are then missing from the reports.</param>
    /// <returns>One report for each size, in the order of <paramref name="sizes"/>.</returns>
    /// <exception cref="ArgumentException">There are no sizes, or one appears twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A size or the number of studies is not positive, there are more than <see cref="int.MaxValue"/> studies in total, or the
    /// number of workers is neither positive nor −1.
    /// </exception>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Distributions;
    ///
    /// // The new lesson adds 5 points on average, but its scores vary more.
    /// var usual = new NormalDistribution(50, 10);
    /// var lesson = new NormalDistribution(55, 15);
    /// var reports = StudySimulation.Run(
    ///     sizes: [40, 80],
    ///     replicates: 10_000,
    ///     seed: 42,
    ///     generate: (size, random) => new SimulatedStudy&lt;(double[] Usual, double[] Lesson)&gt;(
    ///         (usual.Sample(size, random), lesson.Sample(size, random)), Truth: 5),
    ///     analyze: (data, study, cancellationToken) => TTest.TwoSample&lt;double, double&gt;(data.Lesson, data.Usual));
    /// SimulatedRate power = reports[1].GetRate(result => result.PValue &lt;= 0.05);
    /// // power.Rate is about 0.70 with 80 pupils in each group.
    /// </code>
    /// </example>
    public static IReadOnlyList<StudySimulationReport<TResult>> Run<TData, TResult>(
        IReadOnlyList<int> sizes,
        int replicates,
        ulong seed,
        Func<int, IRandomSource, SimulatedStudy<TData>> generate,
        Func<TData, StudyReplicate, CancellationToken, TResult> analyze,
        int maxDegreeOfParallelism = -1,
        StudySimulationProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        ArgumentNullException.ThrowIfNull(generate);
        ArgumentNullException.ThrowIfNull(analyze);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replicates);
        int[] schedule = [.. sizes];
        var total = Validate(schedule, replicates);
        progress?.Begin(total);
        var outcomes = new StudyOutcome<TResult>[schedule.Length][];
        for (var i = 0; i < outcomes.Length; i++)
        {
            outcomes[i] = new StudyOutcome<TResult>[replicates];
        }

        RunAll(total, maxDegreeOfParallelism, i =>
        {
            var (group, index) = Math.DivRem(i, replicates);
            var outcome = Simulate(schedule[group], index, seed, generate, analyze, cancellationToken);
            outcomes[group][index] = outcome;
            progress?.Finish(outcome.Status);
        }, cancellationToken);

        var reports = new StudySimulationReport<TResult>[schedule.Length];
        for (var i = 0; i < reports.Length; i++)
        {
            for (var index = 0; index < replicates; index++)
            {
                outcomes[i][index] ??= new StudyOutcome<TResult>(Start(schedule[i], index, seed).Study, StudyStatus.NotStarted);
            }

            reports[i] = new StudySimulationReport<TResult>(schedule[i], seed, outcomes[i]);
        }

        return reports;
    }

    private static void RunAll(int count, int workers, Action<int> run, CancellationToken cancellationToken)
    {
        if (workers == 1)
        {
            for (var i = 0; i < count && !cancellationToken.IsCancellationRequested; i++)
            {
                run(i);
            }

            return;
        }

        // A large study can take many times as long as a small one. Hand out one study at a time, so that no worker keeps a
        // block of long ones while the others have nothing to do.
        var studies = Partitioner.Create(Enumerable.Range(0, count), EnumerablePartitionerOptions.NoBuffering);
        try
        {
            Parallel.ForEach(studies, new ParallelOptions { MaxDegreeOfParallelism = workers }, (i, loop) =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    loop.Stop();
                    return;
                }

                run(i);
            });
        }
        catch (AggregateException error)
        {
            // Only a lack of memory leaves a study. Throw it as one worker would.
            ExceptionDispatchInfo.Throw(error.InnerExceptions[0]);
        }
    }

    private static int Validate(int[] sizes, int replicates)
    {
        if (sizes.Length == 0)
        {
            throw new ArgumentException("Give at least one size.", nameof(sizes));
        }

        var seen = new HashSet<int>(sizes.Length);
        foreach (var size in sizes)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size, nameof(sizes));
            if (!seen.Add(size))
            {
                throw new ArgumentException(
                    $"The size {size} appears twice. Both would use the same random numbers and give the same results.", nameof(sizes));
            }
        }

        var total = (long)sizes.Length * replicates;
        return total <= int.MaxValue
            ? (int)total
            : throw new ArgumentOutOfRangeException(nameof(replicates), replicates,
                $"Run at most {int.MaxValue} studies over all sizes.");
    }

    private static (StudyReplicate Study, IRandomSource Random) Start(int size, int index, ulong seed)
    {
        // A seed for the analysis that came from the seed plus the number would let the runs of two neighboring seeds share
        // almost all of their analyses. This one is a random number of its own stream.
        var random = PhiloxStreams.Create(seed, RandomStreamOperation.NumericsStudySimulation, size, index);
        return (new StudyReplicate(size, index, random.NextUInt64()), random);
    }

    private static StudyOutcome<TResult> Simulate<TData, TResult>(int size, int index, ulong seed,
        Func<int, IRandomSource, SimulatedStudy<TData>> generate, Func<TData, StudyReplicate, CancellationToken, TResult> analyze,
        CancellationToken cancellationToken)
    {
        var (study, random) = Start(size, index, seed);
        double? truth = null;
        try
        {
            var simulated = generate(size, random);
            truth = simulated.Truth;
            cancellationToken.ThrowIfCancellationRequested();
            return new(study, StudyStatus.Completed, truth, analyze(simulated.Data, study, cancellationToken));
        }
        catch (OperationCanceledException error) when (cancellationToken.IsCancellationRequested)
        {
            return new(study, StudyStatus.Canceled, truth, failure: error);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // The caller's code can fail in any way. Keep the reason and the results of the other studies.
            return new(study, StudyStatus.Failed, truth, failure: error);
        }
    }
}
