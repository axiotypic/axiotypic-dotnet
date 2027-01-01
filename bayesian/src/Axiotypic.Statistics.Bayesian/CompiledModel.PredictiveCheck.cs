// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Simulates the outcomes and compares one of them with its observed values.</summary>
    /// <remarks>
    /// Use the same seed as Simulate for the same replications. Grouped checks need a declared observation target
    /// and one scalar per row. A group label only slices rows. It does not change any fitted effects.
    /// </remarks>
    public PredictiveCheck CheckPredictions(ParameterDraws source, string name, ulong seed,
        PredictionGroups? groups = null, CancellationToken cancellationToken = default)
    {
        var factor = RequireObservation(_observations, source, name, groups, cancellationToken);
        var simulations = Simulate(source, seed, cancellationToken);
        return new PredictiveCheck(name, factor.Data, factor.Target, simulations, groups, supplied: false);
    }

    /// <summary>Retains only a pooled statistic, a statistic per group, or both during simulation.</summary>
    /// <remarks>
    /// Supply at least one statistic. Supply groups and byGroup together. Callbacks must be pure functions
    /// of their input. They run on the observations and then in joint draw order, skipping zero weights.
    /// Uses the same streams as Simulate, including all other outcomes. Use CheckPredictions instead if you
    /// need intervals, PIT values or other statistics later.
    /// </remarks>
    /// <exception cref="ArgumentException">The requested statistics, groups or source are incompatible.</exception>
    /// <exception cref="InvalidOperationException">No comparable observations or no simulator is available.</exception>
    /// <exception cref="ArithmeticException">A statistic or simulation is nonfinite.</exception>
    public ReducedPredictions CheckStatistics(ParameterDraws source, string name, ulong seed,
        DataStatistic? statistic = null, PredictionGroups? groups = null, DataStatistic? byGroup = null,
        CancellationToken cancellationToken = default)
    {
        var factor = RequireObservation(_observations, source, name, groups, cancellationToken);
        var reduction = new PredictionReduction(name, factor.Data, factor.Target, false, statistic, groups, byGroup);
        GenerateRows(source, seed, reduction, cancellationToken);
        return reduction.Result;
    }

    /// <summary>Reduces a named prediction-only outcome against supplied scalar observations in the same row order.</summary>
    /// <remarks>
    /// Copies the observations and checks the supplied simulation keys against the target. Verify the measurement
    /// rule and design as for <see cref="PredictiveCheck.FromSimulations"/>. Supply at least one pure statistic,
    /// and supply groups and byGroup together. Only the statistics are retained.
    /// </remarks>
    public ReducedPredictions CheckSuppliedStatistics(ParameterDraws source, ObservationTarget target,
        ReadOnlySpan<double> observations, ReadOnlySpan<string> simulationKeys, ulong seed,
        DataStatistic? statistic = null, PredictionGroups? groups = null, DataStatistic? byGroup = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        PredictiveCheck.ValidateSupplied(target, observations, simulationKeys, groups);
        var reduction = new PredictionReduction(target.Name, observations.ToArray(), target, true, statistic, groups, byGroup);
        GenerateRows(source, seed, reduction, cancellationToken);
        return reduction.Result;
    }

    internal static ObservedFactor RequireObservation(IReadOnlyList<ObservedFactor> observations,
        ParameterDraws source, string name, PredictionGroups? groups, CancellationToken cancellationToken)
    {
        var factor = FindObservation(observations, source, name, cancellationToken);
        if (factor.Ranges is not null)
        {
            throw new InvalidOperationException($"'{name}' has censored values. Apply the reporting rule to simulated values " +
                "first. For times until an event, use CheckSurvival.");
        }

        if (factor.UpperCounts is not null)
        {
            throw new InvalidOperationException($"'{name}' has count ranges. Apply the same reporting rule to simulated counts first.");
        }

        if (groups is not null)
        {
            groups.Validate(factor.Target, name, nameof(groups));
            if (factor.Data.Length != groups.RowKeys.Count)
            {
                throw new InvalidOperationException($"Grouped checks for '{name}' require one scalar response per row.");
            }
        }

        return factor;
    }

    private static ObservedFactor FindObservation(IReadOnlyList<ObservedFactor> observations, ParameterDraws source,
        string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        return observations.FirstOrDefault(row => row.Name == name)
            ?? throw new InvalidOperationException($"No observed data for '{name}'. A prediction-only outcome has no observations.");
    }
}
