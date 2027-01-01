// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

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
    /// even if you change the effect. This can make the difference between two plans more precise. Use another seed for
    /// an independent run.
    /// </para>
    /// <para>
    /// Study <c>i</c> draws from <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsStudySimulation, size, i)</c>. The
    /// first number is <see cref="StudyReplicate.AnalysisSeed"/>, and <paramref name="generate"/> gets the rest.
    /// </para>
    /// <para>
    /// If a study throws, the report keeps the exception and the other studies go on, except that an
    /// <see cref="OutOfMemoryException"/> ends the run. The run never retries a study with other random numbers.
    /// If the token is canceled, this method returns the results so far.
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
    /// <param name="cancellationToken">Stops the run. The reports count unfinished studies as missing.</param>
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
        var outcomes = new StudyOutcome<TResult>?[schedule.Length][];
        for (var i = 0; i < outcomes.Length; i++)
        {
            outcomes[i] = new StudyOutcome<TResult>?[replicates];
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
            reports[i] = new StudySimulationReport<TResult>(schedule[i], seed, outcomes[i]);
        }

        return reports;
    }

    /// <summary>Saves simulated studies, so that another program can ask about them without running them again.</summary>
    /// <remarks>
    /// <para>
    /// The file has the size, seed, status and true effect of every study, with those that failed, were canceled or never started.
    /// It has only the numbers of a result that you name in <paramref name="values"/>. It has no data and no code.
    /// </para>
    /// <para>
    /// To add studies later, run them with another seed and save all the reports together. The studies that failed stay in the
    /// count.
    /// </para>
    /// </remarks>
    /// <typeparam name="TResult">The type that the analysis returned.</typeparam>
    /// <param name="destination">Receives the file, and stays open. Nothing is written if the reports cannot be saved.</param>
    /// <param name="reports">The reports, from one run or from several with different seeds.</param>
    /// <param name="values">The numbers to save from each result.</param>
    /// <param name="settings">
    /// What a reader needs to know about the simulation, by name, such as the model, the rule for a claim and the version of your
    /// code. It can be null.
    /// </param>
    /// <param name="includeFailureMessages">
    /// Whether to save the message of each exception. By default the file has only the name of its type, because a message can
    /// hold data of yours.
    /// </param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="ArgumentException">
    /// There are no reports or no values, two values or two settings have the same name, a setting has a blank name, or two
    /// reports have the same size and seed. Such reports used the same random numbers, so together they would count the same
    /// studies twice.
    /// </exception>
    /// <exception cref="NotSupportedException">The file would exceed a limit, or a text is not valid Unicode.</exception>
    /// <example>
    /// <code>
    /// using (var file = File.Create("power.studies"))
    /// {
    ///     StudySimulation.Save(file, reports,
    ///         [new("p", result => result.PValue), new("gain", result => result.Estimate)],
    ///         new Dictionary&lt;string, string&gt; { ["claim"] = "p &lt;= 0.05" });
    /// }
    ///
    /// using var saved = File.OpenRead("power.studies");
    /// var studies = StudySimulation.Load(saved);
    /// SimulatedRate power = studies.Reports[0].GetRate(result => result["p"] &lt;= 0.05);
    /// </code>
    /// </example>
    public static void Save<TResult>(Stream destination, IReadOnlyList<StudySimulationReport<TResult>> reports,
        IReadOnlyList<StudyValue<TResult>> values, IReadOnlyDictionary<string, string>? settings = null,
        bool includeFailureMessages = false, SavedFileLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(values);
        StudySimulationReport<TResult>[] allReports = [.. reports];
        StudyValue<TResult>[] allValues = [.. values];
        KeyValuePair<string, string>[] allSettings = [.. settings ?? new Dictionary<string, string>()];
        Check(allReports, allValues, allSettings);
        StudySimulationFormat.Save(destination, allReports, allValues, allSettings, includeFailureMessages,
            limits ?? SavedFileLimits.Default);
    }

    /// <summary>Reads studies that <see cref="Save"/> wrote.</summary>
    /// <param name="source">The stream, at the start of the file. The call reads it to its end and leaves it open.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">
    /// The file is damaged, unknown or larger than a limit, or two of its reports used the same random numbers.
    /// </exception>
    public static SavedStudies Load(Stream source, SavedFileLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return StudySimulationFormat.Load(source, limits ?? SavedFileLimits.Default);
    }

    private static void Check<TResult>(StudySimulationReport<TResult>[] reports, StudyValue<TResult>[] values,
        KeyValuePair<string, string>[] settings)
    {
        if (reports.Length == 0 || Array.IndexOf(reports, null) >= 0)
        {
            throw new ArgumentException("Give at least one report, and no null.", nameof(reports));
        }

        if (values.Length == 0 || Array.IndexOf(values, null) >= 0)
        {
            throw new ArgumentException("Give at least one value to save, and no null.", nameof(values));
        }

        if (values.GroupBy(value => value.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } name)
        {
            throw new ArgumentException($"Two values have the name '{name.Key}'.", nameof(values));
        }

        if (Array.Exists(settings, setting => string.IsNullOrWhiteSpace(setting.Key) || setting.Value is null))
        {
            throw new ArgumentException("Each setting needs a name and a text.", nameof(settings));
        }

        // The dictionary can compare its keys in another way than the file does.
        if (settings.GroupBy(setting => setting.Key, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } setting)
        {
            throw new ArgumentException($"Two settings have the name '{setting.Key}'.", nameof(settings));
        }

        if (reports.GroupBy(report => (report.Size, report.Seed)).FirstOrDefault(group => group.Count() > 1) is { } shared)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Two reports have size {shared.Key.Size} and seed {shared.Key.Seed}, so they used the same random numbers. ") +
                "Use another seed to add studies, and another file for another analysis of the same data.", nameof(reports));
        }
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

    /// <summary>Names a study and gives its random numbers, from the first one after the seed of its analysis.</summary>
    internal static (StudyReplicate Study, IRandomSource Random) Start(int size, int index, ulong seed)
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
