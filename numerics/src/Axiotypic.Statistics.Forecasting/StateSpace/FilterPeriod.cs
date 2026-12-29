// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>The input of a <see cref="KalmanFilter"/> for one period.</summary>
public sealed class FilterPeriod
{
    private readonly double[] _observation;

    /// <summary>Describes a period with readings, any of which can be missing.</summary>
    /// <param name="transition">
    /// How the state moves into this period from the one before. It can be <see langword="null"/> only for the first
    /// period, if the filter starts there.
    /// </param>
    /// <param name="measurement">How the readings depend on the state.</param>
    /// <param name="observation">
    /// A value for each reading of the measurement. NaN marks a missing one. The period keeps a copy.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The transition and the measurement are for states of different lengths, the observation has another length than the
    /// measurement, or a reading is infinite.
    /// </exception>
    public FilterPeriod(StateTransition? transition, StateMeasurement measurement, ReadOnlySpan<double> observation)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        if (transition is not null && transition.StateLength != measurement.StateLength)
        {
            throw new ArgumentException(
                $"The transition is for a state of {transition.StateLength} entries, and the measurement for one of {measurement.StateLength}.",
                nameof(measurement));
        }

        FilterInput.CheckObservation(measurement, observation);
        Transition = transition;
        Measurement = measurement;
        _observation = observation.ToArray();
    }

    /// <summary>Describes a period without readings.</summary>
    /// <inheritdoc cref="FilterPeriod(StateTransition, StateMeasurement, ReadOnlySpan{double})" path="/param[@name='transition']"/>
    public FilterPeriod(StateTransition? transition)
    {
        Transition = transition;
        _observation = [];
    }

    /// <summary>Gets how the state moves into this period, or <see langword="null"/> if none was given.</summary>
    public StateTransition? Transition { get; }

    /// <summary>Gets how the readings depend on the state, or <see langword="null"/> if there are none.</summary>
    public StateMeasurement? Measurement { get; }

    /// <summary>Gets the readings, where NaN marks a missing one. It is empty if there is no measurement.</summary>
    public ReadOnlySpan<double> Observation => _observation;

    internal int? StateLength => Measurement?.StateLength ?? Transition?.StateLength;
}
