// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Observed and replicated values of one named response, in the original row order.</summary>
public sealed class PredictiveCheck
{
    private readonly double[] _observed;
    private readonly VariableDraws _response;

    private bool IsDiscrete => _response.Simulation!.Kind == LikelihoodKind.Probability;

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

    /// <summary>Returns a central predictive interval for each element of <see cref="Observed"/>, in order.</summary>
    /// <remarks>
    /// The endpoints are the two equal-tail quantiles of the replicated responses. Ordinary continuous samples
    /// use linear interpolation. Counts and weighted draws use the inverse empirical CDF. CoveredMass includes
    /// all ties at either endpoint. Each cell of a joint response gets its own marginal interval.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public IReadOnlyList<CredibleInterval> Intervals(double level = 0.9, CancellationToken cancellationToken = default)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var tail = (1 - level) / 2;
        var method = IsDiscrete ? QuantileMethod.InvertedCdf : QuantileMethod.Linear;
        var result = new CredibleInterval[_observed.Length];
        var values = new double[checked(Simulations.Chains * Simulations.Draws)];
        var column = new TensorSpan<double>(values, [Simulations.Chains, Simulations.Draws]);
        var weights = Simulations.Importance?.Normalized;
        var scratch = weights is null ? [] : new double[values.Length];
        Span<double> bounds = stackalloc double[2];
        for (var i = 0; i < result.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _response.CopyDrawsTo(i, column);
            if (weights is null)
            {
                Stats.Quantiles<double>(values, [tail, 1 - tail], bounds, method);
            }
            else
            {
                // Sorting one marginal must leave the weights in joint draw order for the next.
                weights.CopyTo(scratch, 0);
                (bounds[0], bounds[1]) = ImportanceWeights.Quantiles(values, scratch, tail, 1 - tail);
            }

            var lower = bounds[0];
            var upper = bounds[1];
            var mass = _response.Probability(x => x >= lower && x <= upper, i);
            result[i] = new CredibleInterval(lower, upper, mass);
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Returns the predictive probability integral transform for each element of <see cref="Observed"/>.</summary>
    /// <remarks>
    /// For a density, take the share of replications at or below the observation. For a count, take the share
    /// strictly below plus an independent uniform fraction of the ties. See Dunn and Smyth (1996),
    /// https://doi.org/10.1080/10618600.1996.10474708. Both shares use the simulation weights.
    /// The seed controls only the uniforms, one per count in row order. Joint responses give marginal values.
    /// Posterior checks reuse the training observations. For held-out calibration see <see cref="PointwiseLogLikelihood.LooPit"/>.
    /// </remarks>
    public IReadOnlyList<double> Pit(ulong seed, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = new double[_observed.Length];
        // A root stream stays separate from the model's child streams even with the same seed.
        var uniforms = IsDiscrete ? new Philox(seed) : null;
        for (var i = 0; i < result.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observed = _observed[i];
            if (uniforms is null)
            {
                result[i] = _response.Probability(x => x <= observed, i);
            }
            else
            {
                var below = _response.Probability(x => x < observed, i);
                var tied = _response.Probability(x => x == observed, i);
                result[i] = Math.Min(1, below + uniforms.NextDouble() * tied);
            }
        }

        return Array.AsReadOnly(result);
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
