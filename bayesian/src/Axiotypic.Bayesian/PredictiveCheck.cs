// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Observed and replicated values of one named response, in the original row order.</summary>
public sealed class PredictiveCheck
{
    private readonly double[] _observed;
    private readonly VariableDraws _response;

    internal PredictiveCheck(string name, double[] observed, ObservationTarget? target, Predictions simulations,
        PredictionGroups? groups, bool supplied)
    {
        Name = name;
        _observed = observed;
        Target = target;
        Simulations = simulations;
        Groups = groups;
        IsSupplied = supplied;
        _response = simulations[name];
        var rows = _response.Simulation!;
        Trials = rows.Trials is null ? null : Array.AsReadOnly(rows.Trials);
        Offset = rows.Offset;
        UsesNewGroups = rows.UsesNewGroups;
    }

    /// <summary>Gets the name of the response.</summary>
    public string Name { get; }
    /// <summary>Gets the response scale, conditioning rule and row identities when declared.</summary>
    public ObservationTarget? Target { get; }
    /// <summary>Gets the observed data in response order.</summary>
    public ReadOnlySpan<double> Observed => _observed;
    /// <summary>Gets the simulations, including the original parameter draws, seed and weights.</summary>
    public Predictions Simulations { get; }
    /// <summary>Gets the group membership used to slice these rows, if supplied.</summary>
    public PredictionGroups? Groups { get; }
    /// <summary>Gets the trials per row for counts of successes.</summary>
    public IReadOnlyList<int>? Trials { get; }
    /// <summary>Gets the fixed regression offset, including log exposure, if any.</summary>
    public Offset? Offset { get; }
    /// <summary>Whether simulation drew effects for previously unseen groups in this outcome.</summary>
    public bool UsesNewGroups { get; }
    /// <summary>Whether the caller paired supplied observations with simulations.</summary>
    public bool IsSupplied { get; }

    /// <summary>Pairs supplied observations with the output of a named simulator on the same rows.</summary>
    /// <remarks>
    /// For example, declare a prediction-only outcome for new groups. Give the observed keys in the target
    /// and the simulation keys in the order used by the simulator. The caller must verify the prediction
    /// question and measurement process. Conditional means are not replicated observations.
    /// </remarks>
    public static PredictiveCheck FromSimulations(ObservationTarget target, ReadOnlySpan<double> observations,
        Predictions simulations, ReadOnlySpan<string> simulationKeys, PredictionGroups? groups = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(simulations);
        ObservationTarget.CheckCount(target, observations.Length);
        var response = simulations.FindVariable(target.Name)
            ?? throw new ArgumentException($"No simulations for '{target.Name}'.", nameof(simulations));
        if (response.Simulation is not { } rows)
        {
            throw new ArgumentException($"Use replicated observations from Simulate for '{target.Name}'.", nameof(simulations));
        }

        if (rows.Observed)
        {
            throw new ArgumentException($"Use CheckPredictions for observed response '{target.Name}'.", nameof(simulations));
        }

        if (response.Dimension?.RowLength != 1 || response.Length != observations.Length)
        {
            throw new ArgumentException($"Expected one simulated value per row of '{target.Name}'.", nameof(simulations));
        }

        if (ObservationKeys.Mismatch(target.RowKeys, ObservationKeys.Copy(simulationKeys)) is { } mismatch)
        {
            throw new ArgumentException(mismatch, nameof(simulationKeys));
        }

        groups?.Validate(target, target.Name);
        PointwiseLogLikelihood.CheckObservations(rows.Kind, observations, rows.Trials);
        if (rows.Kind == LikelihoodKind.Probability && rows.Trials is null)
        {
            for (var i = 0; i < observations.Length; i++)
            {
                if (!double.IsInteger(observations[i]) || observations[i] < 0)
                {
                    throw new ArgumentException($"Expected a nonnegative count at row {i}.", nameof(observations));
                }
            }
        }

        return new PredictiveCheck(target.Name, observations.ToArray(), target, simulations, groups, supplied: true);
    }

    /// <summary>Applies the same statistic to all observed rows and to each replicated dataset.</summary>
    public PredictiveStatistic Statistic(DataStatistic statistic, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        cancellationToken.ThrowIfCancellationRequested();
        return new PredictiveStatistic(this, [], statistic(_observed),
            (chain, draw) => statistic(_response.Row(chain, draw)), cancellationToken);
    }

    /// <summary>Applies one statistic within each group, keeping the joint draw indices.</summary>
    public GroupedStatistics ByGroup(DataStatistic statistic, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        var groups = Groups ?? throw new InvalidOperationException($"Supply group labels for '{Name}' before simulation.");
        var results = new Dictionary<string, PredictiveStatistic>(StringComparer.Ordinal);
        foreach (var group in groups.Names)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indices = groups.Indices(group);
            var slice = new double[indices.Length];
            double Evaluate(ReadOnlySpan<double> values)
            {
                for (var i = 0; i < indices.Length; i++)
                {
                    slice[i] = values[indices[i]];
                }

                return statistic(slice);
            }

            results.Add(group, new PredictiveStatistic(this, [group], Evaluate(_observed),
                (chain, draw) => Evaluate(_response.Row(chain, draw)), cancellationToken));
        }

        return new GroupedStatistics(groups.Names, results);
    }
}
