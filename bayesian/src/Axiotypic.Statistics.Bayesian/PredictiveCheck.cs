// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares one observed response with repeated datasets simulated from the model.</summary>
/// <remarks>
/// Use <see cref="Statistic"/> to check a feature of the whole dataset, such as its largest value.
/// Use <see cref="Intervals"/> to compare individual measurements with their predictions. Checks made
/// with the fitted data can reveal discrepancies even when the sampler ran well.
/// </remarks>
public sealed class PredictiveCheck
{
    private readonly double[] _observed;
    private readonly Predictions? _simulations;
    private readonly VariableDraws? _response;

    private bool IsDiscrete => Response.Simulation!.Kind == LikelihoodKind.Probability;
    private VariableDraws Response => _response ?? throw MissingResponses();

    private InvalidOperationException MissingResponses() =>
        new($"The statistics-only check for '{Name}' did not retain simulated responses. Use CheckPredictions " +
            "or pair Simulate with FromSimulations to calculate additional statistics, intervals or PIT values.");

    internal PredictiveCheck(string name, double[] observed, ObservationTarget? target, Predictions simulations,
        PredictionGroups? groups, bool supplied)
        : this(name, observed, target, simulations.Source, simulations.Seed!.Value, simulations[name].Simulation!,
            groups, supplied)
    {
        _simulations = simulations;
        _response = simulations[name];
    }

    internal PredictiveCheck(string name, double[] observed, ObservationTarget? target, ParameterDraws source,
        ulong seed, SimulationRows rows, PredictionGroups? groups, bool supplied)
    {
        Name = name;
        _observed = observed;
        Target = target;
        Source = source;
        Seed = seed;
        Groups = groups;
        IsSupplied = supplied;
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
    /// <summary>Gets the original parameter draws, including the weights and joint order.</summary>
    public ParameterDraws Source { get; }
    /// <summary>Gets the seed used for the simulations.</summary>
    public ulong Seed { get; }
    /// <summary>Whether this check retained the simulated responses.</summary>
    public bool HasSimulations => _simulations is not null;
    /// <summary>Gets the simulations, including the original parameter draws, seed and weights.</summary>
    /// <exception cref="InvalidOperationException">Only statistics were retained.</exception>
    public Predictions Simulations => _simulations ?? throw MissingResponses();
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
        var response = simulations.FindVariable(target.Name)
            ?? throw new ArgumentException($"No simulations for '{target.Name}'.", nameof(simulations));
        if (response.Simulation is not { } rows)
        {
            throw new ArgumentException($"Use replicated observations from Simulate for '{target.Name}'.", nameof(simulations));
        }

        ValidateSupplied(target, observations, simulationKeys, groups);
        ValidateResponse(target, observations, rows, response.Dimension?.RowLength, response.Length);
        return new PredictiveCheck(target.Name, observations.ToArray(), target, simulations, groups, supplied: true);
    }

    internal static void ValidateSupplied(ObservationTarget target, ReadOnlySpan<double> observations,
        ReadOnlySpan<string> simulationKeys, PredictionGroups? groups)
    {
        ObservationTarget.CheckCount(target, observations.Length);
        if (ObservationKeys.Mismatch(target.RowKeys, ObservationKeys.Copy(simulationKeys)) is { } mismatch)
        {
            throw new ArgumentException(mismatch, nameof(simulationKeys));
        }

        groups?.Validate(target, target.Name, nameof(groups));
    }

    internal static void ValidateResponse(ObservationTarget target, ReadOnlySpan<double> observations, SimulationRows rows,
        int? rowLength, int length)
    {
        if (rows.Observed)
        {
            throw new ArgumentException($"Use CheckPredictions or CheckStatistics for observed response '{target.Name}'.",
                nameof(target));
        }

        if (rowLength != 1 || length != observations.Length)
        {
            throw new ArgumentException($"Expected one simulated value per row of '{target.Name}'.", nameof(observations));
        }

        PointwiseLogLikelihood.CheckObservations(rows.Kind, observations, rows.Trials);
        if (rows.Kind == LikelihoodKind.Probability && rows.Trials is null)
        {
            for (var i = 0; i < observations.Length; i++)
            {
                if (!double.IsInteger(observations[i]) || observations[i] < 0 || observations[i] >= rows.Answers?.Length)
                {
                    throw new ArgumentException(rows.Answers is { } answers
                        ? $"Expected the position of an answer, from 0 to {answers.Length - 1} at row {i}."
                        : $"Expected a nonnegative count at row {i}.", nameof(observations));
                }
            }
        }
    }

    /// <summary>Applies the same statistic to all observed rows and to each replicated dataset.</summary>
    /// <exception cref="InvalidOperationException">Only statistics were retained.</exception>
    public PredictiveStatistic Statistic(DataStatistic statistic, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        cancellationToken.ThrowIfCancellationRequested();
        var response = Response;
        return new PredictiveStatistic(this, [], statistic(_observed),
            (chain, draw) => statistic(response.Row(chain, draw)), cancellationToken);
    }

    /// <summary>Returns a central predictive interval for each element of <see cref="Observed"/>, in order.</summary>
    /// <remarks>
    /// The endpoints are the two equal-tail quantiles of the replicated responses. Ordinary continuous samples
    /// use linear interpolation. Counts and weighted draws use the inverse empirical CDF. CoveredMass includes
    /// all ties at either endpoint. Each cell of a joint response gets its own marginal interval. Each interval
    /// records its level, its kind and the rule in <see cref="CredibleInterval.QuantileMethod"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="InvalidOperationException">Only statistics were retained.</exception>
    public IReadOnlyList<CredibleInterval> Intervals(double level = 0.9, CancellationToken cancellationToken = default)
    {
        SummaryOptions.CheckLevel(level);
        cancellationToken.ThrowIfCancellationRequested();
        var response = Response;
        var tail = (1 - level) / 2;
        var result = new CredibleInterval[_observed.Length];
        var values = new double[checked(Simulations.Chains * Simulations.Draws)];
        var column = new TensorSpan<double>(values, [Simulations.Chains, Simulations.Draws]);
        var weights = Simulations.Importance?.Normalized;
        var method = IsDiscrete || weights is not null ? QuantileMethod.InvertedCdf : QuantileMethod.Linear;
        var scratch = weights is null ? [] : new double[values.Length];
        Span<double> bounds = stackalloc double[2];
        for (var i = 0; i < result.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            response.CopyDrawsTo(i, column);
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
            var mass = response.Probability(x => x >= lower && x <= upper, i);
            result[i] = new CredibleInterval(lower, upper, mass)
            {
                Level = level,
                Kind = SummaryInterval.Central,
                QuantileMethod = method,
            };
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Returns the predictive probability integral transform for each element of <see cref="Observed"/>.</summary>
    /// <remarks>
    /// The probability integral transform (PIT) locates each observation in its predictive distribution.
    /// A value near zero means the observation was unusually low. A value near one means it was unusually high.
    /// For a density, take the share of replications at or below the observation. For a count, take the share
    /// strictly below plus an independent uniform fraction of the ties. See
    /// <see href="https://doi.org/10.1080/10618600.1996.10474708">Dunn and Smyth (1996)</see>, section 3.
    /// Both shares use the simulation weights.
    /// The seed controls only the uniforms, one per count in row order. A count from a row without trials can only be 0, so
    /// its value is the uniform itself. <see cref="CheckCalibration"/> leaves it out. Joint responses give marginal values.
    /// Posterior checks reuse the training observations. For held-out calibration see <see cref="PointwiseLogLikelihood.LooPit"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A measurement is missing or no simulations were kept.</exception>
    public IReadOnlyList<double> Pit(ulong seed, CancellationToken cancellationToken = default)
        => Array.AsReadOnly(CalculatePit(seed, correct: false, cancellationToken));

    /// <summary>Tests whether the predictive PIT values spread evenly across observations.</summary>
    /// <param name="seed">Seed for the finite simulation correction and, for counts, randomization within ties.</param>
    /// <param name="level">The significance level, strictly between 0 and 0.5.</param>
    /// <param name="cancellationToken">Cancels the calculation between observations.</param>
    /// <remarks>
    /// Corrects each simulated share for the number of draws. The correction is approximate for weighted or dependent
    /// draws. A posterior check reuses the training data. Use leave-one-out predictions to check held-out observations.
    /// A count from a row without trials can only be 0, whatever the model is, so the check leaves it out.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 0.5).</exception>
    /// <exception cref="InvalidOperationException">
    /// A measurement is missing, no simulations were kept or no observation has trials.
    /// </exception>
    public CalibrationReport CheckCalibration(ulong seed, double level = 0.05, CancellationToken cancellationToken = default)
    {
        CalibrationReport.CheckLevel(level);
        var corrected = CalculatePit(seed, correct: true, cancellationToken);
        if (corrected.Length > 0 && Enumerable.Range(0, corrected.Length).All(HasNoTrials))
        {
            throw new InvalidOperationException($"No observation of '{Name}' has trials, so there is nothing to check.");
        }

        return new CalibrationReport(corrected, level, HasNoTrials, reusesData: !IsSupplied && Source is not PriorDraws);
    }

    // A table of category counts has one total for each row and one observation for each cell.
    private bool HasNoTrials(int i) => Trials is { } trials && trials[i / (_observed.Length / trials.Count)] == 0;

    private double[] CalculatePit(ulong seed, bool correct, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var response = Response;
        CalibrationReport.RequireMeasurements(_observed);
        var result = new double[_observed.Length];
        // A root stream stays separate from the model's child streams even with the same seed.
        var discrete = IsDiscrete;
        var uniforms = discrete || correct ? new Philox(seed) : null;
        var draws = checked(Simulations.Chains * Simulations.Draws);
        for (var i = 0; i < result.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observed = _observed[i];
            var uniform = uniforms?.NextDouble() ?? 0;
            if (!discrete)
            {
                result[i] = response.Probability(x => x <= observed, i);
            }
            else
            {
                var below = response.Probability(x => x < observed, i);
                var tied = response.Probability(x => x == observed, i);
                result[i] = Math.Min(1, below + uniform * tied);
            }

            if (correct)
            {
                result[i] = CalibrationReport.Correct(result[i], draws, uniform);
            }
        }

        return result;
    }

    /// <summary>Applies one statistic within each group, keeping the joint draw indices.</summary>
    /// <exception cref="InvalidOperationException">Only statistics were retained or group labels are missing.</exception>
    public GroupedStatistics ByGroup(DataStatistic statistic, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        var response = Response;
        var groups = Groups ?? throw new InvalidOperationException($"Supply group labels for '{Name}' before simulation.");
        var results = new Dictionary<string, PredictiveStatistic>(StringComparer.Ordinal);
        foreach (var group in groups.Names)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var evaluate = groups.Slice(group, statistic);
            results.Add(group, new PredictiveStatistic(this, [group], evaluate(_observed),
                (chain, draw) => evaluate(response.Row(chain, draw)), cancellationToken));
        }

        return new GroupedStatistics(groups.Names, results);
    }
}
