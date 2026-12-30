// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>The simulated studies of one size.</summary>
/// <remarks>
/// Ask <see cref="GetRate(Func{TResult, bool}, double)"/> how often the studies met a goal. You can ask about any number of
/// goals without running the studies again.
/// </remarks>
/// <typeparam name="TResult">The type that the analysis returns.</typeparam>
public sealed class StudySimulationReport<TResult>
{
    // Null stands for a study that never started. Outcomes would make a random stream for each of those.
    private readonly StudyOutcome<TResult>?[] _outcomes;

    internal StudySimulationReport(int size, ulong seed, StudyOutcome<TResult>?[] outcomes)
    {
        Size = size;
        Seed = seed;
        _outcomes = outcomes;
        Outcomes = new StudyOutcomeList<TResult>(size, seed, outcomes);
        Completed = outcomes.Count(outcome => outcome?.Status == StudyStatus.Completed);
        Failed = outcomes.Count(outcome => outcome?.Status == StudyStatus.Failed);
        Canceled = outcomes.Count(outcome => outcome?.Status == StudyStatus.Canceled);
    }

    /// <summary>Gets the size of each study, such as the number of people in each group.</summary>
    public int Size { get; }

    /// <summary>Gets the seed of the simulation.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the random streams of the studies, in the order of <see cref="Outcomes"/>.</summary>
    /// <remarks>
    /// The first number of a stream is the seed of the analysis, <see cref="StudyReplicate.AnalysisSeed"/>. The numbers after it
    /// make the data.
    /// </remarks>
    public PhiloxStreamRange Streams => new(Seed, RandomStreamOperation.NumericsStudySimulation, Scheduled, Size);

    /// <summary>Gets what happened to each study, in the order of their numbers.</summary>
    public IReadOnlyList<StudyOutcome<TResult>> Outcomes { get; }

    /// <summary>Gets the number of studies that the simulation was asked for.</summary>
    public int Scheduled => _outcomes.Length;

    /// <summary>Gets the number of studies with a result.</summary>
    public int Completed { get; }

    /// <summary>Gets the number of studies that threw an exception. <see cref="StudyOutcome{TResult}.Failure"/> has it.</summary>
    public int Failed { get; }

    /// <summary>Gets the number of studies that a cancellation interrupted.</summary>
    public int Canceled { get; }

    /// <summary>Gets the number of studies that a cancellation kept from starting.</summary>
    public int NotStarted => Scheduled - Completed - Failed - Canceled;

    // The number of parameters of the goal tells the two overloads apart.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Calculates how often the result of a study meets a goal, such as a p-value of at most 0.05.</summary>
    /// <param name="goal">Says whether a result meets the goal. It is called once for each study that has a result.</param>
    /// <param name="level">The confidence level of the interval for the rate.</param>
    /// <returns>The rate. It is NaN, with bounds, if any study failed or the run was canceled.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public SimulatedRate GetRate(Func<TResult, bool> goal, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return Count(outcome => goal(outcome.Result), level);
    }

    /// <summary>
    /// Calculates how often the result and the true effect of a study together meet a goal, such as a significant gain where
    /// there really is one.
    /// </summary>
    /// <param name="goal">Says whether a result and its true effect meet the goal. It is called once for each study that has a
    /// result.</param>
    /// <param name="level">The confidence level of the interval for the rate.</param>
    /// <returns><inheritdoc cref="GetRate(Func{TResult, bool}, double)" path="/returns"/></returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public SimulatedRate GetRate(Func<TResult, double, bool> goal, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return Count(outcome => goal(outcome.Result, outcome.Truth.GetValueOrDefault()), level);
    }
#pragma warning restore RS0026

    /// <summary>Gives the size, the counts and the type of the first failure, if there is one.</summary>
    /// <remarks>
    /// The message of the exception is left out, because it can hold data of the caller. <see cref="StudyOutcome{TResult}.Failure"/>
    /// has it.
    /// </remarks>
    public override string ToString()
    {
        var text = string.Create(CultureInfo.InvariantCulture,
            $"Size {Size}, seed {Seed}: {Scheduled} studies, {Completed} completed, {Failed} failed, {Canceled + NotStarted} canceled");
        return _outcomes.FirstOrDefault(outcome => outcome?.Status == StudyStatus.Failed) is { Failure: { } failure } first
            ? string.Create(CultureInfo.InvariantCulture,
                $"{text}. Study {first.Study.Index} failed first with {failure.GetType().Name}.")
            : text;
    }

    private SimulatedRate Count(Func<StudyOutcome<TResult>, bool> goal, double level)
    {
        // Check this before the goal runs. A goal that throws would hide the wrong level.
        StudentTInference.ValidateLevel(level);
        var met = _outcomes.Count(outcome => outcome is { Status: StudyStatus.Completed } && goal(outcome));
        return new(met, Scheduled - Completed, Scheduled, level);
    }
}
