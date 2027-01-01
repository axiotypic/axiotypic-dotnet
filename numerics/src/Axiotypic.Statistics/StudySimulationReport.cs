// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>The simulated studies of one size.</summary>
/// <remarks>
/// <para>
/// Ask <see cref="GetRate(Func{TResult, bool}, double)"/> how often the studies met a goal. You can ask about any number of
/// goals without running the studies again.
/// </para>
/// <para>
/// The other methods compare the results with the true effect. They show whether an analysis is right on average
/// (<see cref="GetBias"/>), whether its intervals hold the true effect as often as they claim (<see cref="GetCoverage"/>), and
/// how far a significant result can mislead (<see cref="GetWrongSignRate"/> and <see cref="GetExaggeration"/>).
/// </para>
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

    /// <summary>Gets the studies that started.</summary>
    internal IEnumerable<StudyOutcome<TResult>> Started => _outcomes.OfType<StudyOutcome<TResult>>();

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

    // The number of functions, and of the parameters of the goal, tells the overloads apart.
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

    /// <summary>
    /// Calculates how often the result of a study meets a goal while its true effect meets a condition, such as a claim of a gain
    /// where there really is one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rate is a share of all studies, as in the other overloads. The two functions are apart so that a study without a result
    /// can be judged by its true effect. If that does not meet the condition, no result could have met both, so the study is not
    /// missing. <see cref="GetRate(Func{TResult, double, bool}, double)"/> cannot know this and counts it as missing.
    /// </para>
    /// <para>
    /// A study still counts as missing if its true effect is unknown, because it never started or its data could not be made.
    /// </para>
    /// </remarks>
    /// <param name="goal">Says whether a result meets the goal. It is called once for each study that has a result and a true
    /// effect that meets the condition.</param>
    /// <param name="truth">Says whether a true effect meets the condition. It is called once for each study with a known true
    /// effect.</param>
    /// <param name="level">The confidence level of the interval for the rate.</param>
    /// <returns>The rate. It is NaN, with bounds, if any study is missing.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public SimulatedRate GetRate(Func<TResult, bool> goal, Func<double, bool> truth, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(goal);
        ArgumentNullException.ThrowIfNull(truth);

        // Check this before the functions run. One that throws would hide the wrong level.
        StudentTInference.ValidateLevel(level);
        var (met, missing) = (0, 0);
        foreach (var outcome in _outcomes)
        {
            if (outcome?.Truth is { } effect && !truth(effect))
            {
                continue;
            }

            if (outcome is null || !outcome.TryGetResult(out var result))
            {
                missing++;
            }
            else if (goal(result))
            {
                met++;
            }
        }

        return new(met, missing, Scheduled, level);
    }
#pragma warning restore RS0026

    /// <summary>Calculates the bias of an estimate, which is the average of the estimate minus the true effect.</summary>
    /// <remarks>
    /// Single estimates are too high or too low by chance. Without bias, these errors average to zero. A bias that is small next
    /// to its <see cref="SimulatedMean.StandardError"/> could be chance too.
    /// </remarks>
    /// <param name="estimate">Gets the estimate of the effect from a result.</param>
    /// <param name="level">The confidence level of the interval for the bias.</param>
    /// <returns>The bias, in the units of the estimate. It is NaN if any study has no result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="InvalidOperationException">The true effect of a study is NaN or infinite.</exception>
    public SimulatedMean GetBias(Func<TResult, double> estimate, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        CheckComparison(level);
        return Average((result, truth) => (estimate(result), truth), level);
    }

    /// <summary>Calculates how often an interval contains the true effect.</summary>
    /// <remarks>
    /// For a 95% confidence interval, compare the rate with 0.95. Allow for random error in the simulation.
    /// </remarks>
    /// <param name="interval">Gets the interval from a result. It contains its ends. If an end is NaN, or the ends are in the wrong
    /// order, it contains nothing.</param>
    /// <param name="level">The confidence level of the interval for the rate, and not that of the intervals of the studies.</param>
    /// <returns><inheritdoc cref="GetRate(Func{TResult, bool}, double)" path="/returns"/></returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="InvalidOperationException">The true effect of a study is NaN or infinite.</exception>
    public SimulatedRate GetCoverage(Func<TResult, (double Lower, double Upper)> interval, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(interval);
        CheckComparison(level);
        return GetRate((result, truth) =>
        {
            var (lower, upper) = interval(result);
            return lower <= truth && truth <= upper;
        }, level);
    }

    /// <summary>Calculates the average width of an interval.</summary>
    /// <param name="interval">Gets the interval from a result.</param>
    /// <param name="level">The confidence level of the interval for the average, and not that of the intervals of the studies.</param>
    /// <returns>
    /// The average width, in the units of the interval. It is NaN if any study has no result, or if the ends of any interval are
    /// NaN or in the wrong order.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public SimulatedMean GetMeanWidth(Func<TResult, (double Lower, double Upper)> interval, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(interval);
        StudentTInference.ValidateLevel(level);
        return Average((result, _) =>
        {
            var (lower, upper) = interval(result);
            return upper < lower ? (double.NaN, double.NaN) : (upper, lower);
        }, level);
    }

    /// <summary>Calculates how often the estimate has the wrong sign in a study that claims an effect.</summary>
    /// <remarks>
    /// <para>
    /// Only studies that claim an effect count, so <see cref="SimulatedRate.Studies"/> is their number and that of the missing
    /// studies. An estimate of zero or NaN has no sign. A claim with such an estimate counts as wrong.
    /// </para>
    /// <para>
    /// If the true effect of a study is zero, no sign is right. Such a study does not count here, even if it failed. Its claim
    /// is a false positive, which <see cref="GetRate(Func{TResult, double, bool}, double)"/> can count. Gelman and Carlin (2014)
    /// call the wrong-sign rate the type S error rate.
    /// </para>
    /// </remarks>
    /// <param name="estimate">Gets the estimate of the effect from a result.</param>
    /// <param name="claim">Says whether a study claims an effect, for example because its p-value is at most 0.05.</param>
    /// <param name="level">The confidence level of the interval for the rate.</param>
    /// <returns>
    /// The rate. It is NaN if no study claims an effect. It is NaN, with bounds, if any study failed or the run was canceled.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="InvalidOperationException">The true effect of a study is NaN or infinite.</exception>
    public SimulatedRate GetWrongSignRate(Func<TResult, double> estimate, Func<TResult, bool> claim, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(claim);
        CheckComparison(level);
        var (wrong, claims, missing) = (0, 0, 0);
        foreach (var outcome in _outcomes)
        {
            if (outcome?.Truth is 0.0)
            {
                continue;
            }

            if (outcome is null || !outcome.TryGetResult(out var result))
            {
                missing++;
            }
            else if (claim(result))
            {
                claims++;
                var value = estimate(result);
                wrong += (outcome.Truth > 0.0 ? value > 0.0 : value < 0.0) ? 0 : 1;
            }
        }

        return new(wrong, missing, claims + missing, level);
    }

    /// <summary>
    /// Calculates how much the estimate exaggerates the effect, on average, in a study that claims one.
    /// </summary>
    /// <remarks>
    /// This is the average absolute estimate divided by the absolute true effect. A study with low power can overestimate
    /// the size of an effect when it detects one. Gelman and Carlin (2014) call this the exaggeration ratio, or type M error.
    /// </remarks>
    /// <param name="estimate"><inheritdoc cref="GetWrongSignRate" path="/param[@name='estimate']"/></param>
    /// <param name="claim"><inheritdoc cref="GetWrongSignRate" path="/param[@name='claim']"/></param>
    /// <param name="level">The confidence level of the interval for the average.</param>
    /// <returns>
    /// The average ratio, where 1 means no exaggeration. It is NaN if the true effect is zero, if no study claims an effect, or if
    /// any study has no result.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="InvalidOperationException">
    /// The true effect of a study is NaN or infinite, or the studies have different true effects. With different ones, the ratio
    /// would depend mostly on the studies with an effect near zero.
    /// </exception>
    public SimulatedMean GetExaggeration(Func<TResult, double> estimate, Func<TResult, bool> claim, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(claim);
        var effect = CheckComparison(level, requireCommonEffect: true);
        if (effect is null or 0.0)
        {
            return new([], 0, Scheduled - Completed, level);
        }

        var sizes = new List<double>();
        foreach (var outcome in _outcomes)
        {
            if (outcome is not null && outcome.TryGetResult(out var result) && claim(result))
            {
                sizes.Add(Math.Abs(estimate(result)));
            }
        }

        if (sizes.Count == 0)
        {
            return new([], 0, Scheduled - Completed, level);
        }

        // Bring the largest estimate and the effect near one, so that a ratio fits if the average does.
        var largest = sizes.Max();
        var sizeExponent = largest > 0.0 && double.IsFinite(largest) ? Math.ILogB(largest) : 0;
        var effectExponent = Math.ILogB(effect.Value);
        var scaledEffect = Math.Abs(double.ScaleB(effect.Value, -effectExponent));
        var ratios = CollectionsMarshal.AsSpan(sizes);
        foreach (ref var size in ratios)
        {
            size = double.ScaleB(size, -sizeExponent) / scaledEffect;
        }

        return new(ratios, sizeExponent - effectExponent, Scheduled - Completed, level);
    }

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
                $"{text}. Study {first.Study.Index} failed first with {(failure as SavedStudyException)?.TypeName ?? failure.GetType().Name}.")
            : text;
    }

    /// <summary>Checks the level and true effects before a callback runs. Returns the common effect if required and known.</summary>
    private double? CheckComparison(double level, bool requireCommonEffect = false)
    {
        StudentTInference.ValidateLevel(level);
        double? effect = null;
        for (var i = 0; i < _outcomes.Length; i++)
        {
            if (_outcomes[i]?.Truth is not { } truth)
            {
                continue;
            }

            if (!double.IsFinite(truth))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The true effect of study {i} is {truth}, so its result cannot be compared with it."));
            }

            if (requireCommonEffect)
            {
                effect ??= truth;
                if (truth != effect.Value)
                {
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                        $"The exaggeration needs one true effect, but these studies have different ones, such as {effect} and {truth}."));
                }
            }
        }

        return effect;
    }

    /// <summary>Averages a difference over the studies.</summary>
    private SimulatedMean Average(Func<TResult, double, (double From, double Subtract)> difference, double level)
    {
        var values = new double[Completed];
        var count = 0;
        var scale = 1.0;
        foreach (var outcome in _outcomes)
        {
            if (outcome is not { Status: StudyStatus.Completed })
            {
                continue;
            }

            var (from, subtract) = difference(outcome.Result, outcome.Truth.GetValueOrDefault());
            var value = (scale * from) - (scale * subtract);
            if (double.IsInfinity(value) && double.IsFinite(from) && double.IsFinite(subtract))
            {
                // Halving first can erase small differences. Change units only if a difference overflows.
                scale = 0.5;
                foreach (ref var previous in values.AsSpan(0, count))
                {
                    previous *= scale;
                }

                value = (scale * from) - (scale * subtract);
            }

            values[count++] = value;
        }

        return new(values, scale == 1.0 ? 0 : 1, Scheduled - Completed, level);
    }

    private SimulatedRate Count(Func<StudyOutcome<TResult>, bool> goal, double level)
    {
        // Check this before the goal runs. A goal that throws would hide the wrong level.
        StudentTInference.ValidateLevel(level);
        var met = _outcomes.Count(outcome => outcome is { Status: StudyStatus.Completed } && goal(outcome));
        return new(met, Scheduled - Completed, Scheduled, level);
    }
}
