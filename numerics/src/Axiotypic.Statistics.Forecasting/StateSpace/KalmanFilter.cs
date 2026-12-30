// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>Follows a state that is never seen directly, using the readings of each period in turn.</summary>
/// <remarks>
/// <para>
/// The state moves by a <see cref="StateTransition"/> and the readings follow from it by a
/// <see cref="StateMeasurement"/>. Every error is normal, and every setting is known and can differ between periods. The
/// result for a period depends only on that period and the ones before it.
/// </para>
/// <para>
/// Both methods repeat <see cref="FilterState.Predict"/> and <see cref="FilterState.Observe"/>. Call those yourself if a
/// setting depends on an earlier result, for example to choose where to measure next.
/// </para>
/// <para>
/// To continue when more periods arrive, pass the last result as the start with <see cref="StartingTime.PeriodBefore"/>.
/// The log likelihood then continues too.
/// </para>
/// </remarks>
public static class KalmanFilter
{
    /// <summary>Filters every period and returns the last result.</summary>
    /// <param name="start">What is known about the state before the first reading.</param>
    /// <param name="startingTime">Which period <paramref name="start"/> describes.</param>
    /// <param name="periods">Every period in order of time, including those without readings.</param>
    /// <returns>
    /// The result for the last period. If a period fails, this is its result, whose status gives the reason.
    /// <see cref="RunWithHistory"/> shows which period it was.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// There are no periods, one is <see langword="null"/>, lacks a transition that the filter needs or is for a state of
    /// another length.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startingTime"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">The step to <paramref name="start"/> failed.</exception>
    public static FilterUpdate Run(FilterState start, StartingTime startingTime, IReadOnlyList<FilterPeriod> periods) =>
        Filter(start, startingTime, periods, history: null);

    /// <summary>Filters every period and returns the result for each.</summary>
    /// <returns>
    /// The results in order of time. If a period fails, its result is the last, so the list is shorter than
    /// <paramref name="periods"/> unless that was the last period. Check whether the last result succeeded.
    /// </returns>
    /// <remarks>
    /// Each result holds two covariances, of the prediction and of the update. If you need only the last result,
    /// <see cref="Run"/> uses less memory.
    /// </remarks>
    /// <inheritdoc cref="Run" path="/param"/>
    /// <inheritdoc cref="Run" path="/exception"/>
    public static IReadOnlyList<FilterUpdate> RunWithHistory(FilterState start, StartingTime startingTime,
        IReadOnlyList<FilterPeriod> periods)
    {
        var history = new List<FilterUpdate>();
        _ = Filter(start, startingTime, periods, history);
        return history.AsReadOnly();
    }

    private static FilterUpdate Filter(FilterState start, StartingTime startingTime, IReadOnlyList<FilterPeriod> periods,
        List<FilterUpdate>? history)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(periods);
        Check(start, startingTime, periods);
        var update = Step(start, startingTime == StartingTime.FirstPeriod ? null : periods[0].Transition, periods[0]);
        history?.Add(update);
        for (var i = 1; i < periods.Count && update.Succeeded; i++)
        {
            update = Step(update, periods[i].Transition, periods[i]);
            history?.Add(update);
        }

        return update;
    }

    private static FilterUpdate Step(FilterState state, StateTransition? transition, FilterPeriod period)
    {
        var prediction = transition is null ? state : state.Predict(transition);
        if (!prediction.Succeeded)
        {
            return new FilterUpdate(prediction, prediction.Status);
        }

        return period.Measurement is null
            ? prediction.SkipObservation([])
            : prediction.Observe(period.Measurement, period.Observation);
    }

    // Look at every period first, so that a mistake in the last one does not waste the work on the others.
    private static void Check(FilterState start, StartingTime startingTime, IReadOnlyList<FilterPeriod> periods)
    {
        if (startingTime is not (StartingTime.FirstPeriod or StartingTime.PeriodBefore))
        {
            throw new ArgumentOutOfRangeException(nameof(startingTime), startingTime, "The starting time is not defined.");
        }

        start.EnsureSucceeded();
        if (periods.Count == 0)
        {
            throw new ArgumentException("The filter needs at least one period.", nameof(periods));
        }

        for (var i = 0; i < periods.Count; i++)
        {
            var period = periods[i] ?? throw new ArgumentException($"The period at index {i} is null.", nameof(periods));
            if (period.Transition is null && (i > 0 || startingTime == StartingTime.PeriodBefore))
            {
                throw new ArgumentException($"The period at index {i} needs a transition.", nameof(periods));
            }

            if (period.StateLength is int length && length != start.Length)
            {
                throw new ArgumentException(
                    $"The period at index {i} is for a state of {length} entries, but the start has {start.Length}.",
                    nameof(periods));
            }
        }
    }
}
