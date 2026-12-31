// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Conditioning;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>What is known about a state in one period: its mean, its covariance and the evidence so far.</summary>
/// <remarks>
/// <para>
/// The state has a normal distribution. Start with <see cref="Create"/>. Then call <see cref="Predict"/> to move to the
/// next period and <see cref="Observe"/> to use the readings of a period. Each returns a new state and leaves this one
/// as it was, so earlier states never depend on later readings. Keep the states that you want for a history.
/// </para>
/// <para>
/// A step can fail for reasons that depend on the values. Check <see cref="Succeeded"/> before using the state.
/// If the step failed, <see cref="Status"/> gives the reason and <see cref="FilterUpdate.Prediction"/> remains available
/// on an update. No step adjusts an input to make the calculation succeed.
/// </para>
/// </remarks>
public class FilterState
{
    private readonly double[] _mean;
    private readonly double[] _covariance;

    // Keep the sum unrounded, so that many small terms do not lose digits.
    private readonly ExactProductSum _logLikelihood;

    private protected FilterState(double[] mean, double[] covariance, in ExactProductSum logLikelihood)
    {
        _mean = mean;
        _covariance = covariance;
        _logLikelihood = logLikelihood;
    }

    private protected FilterState(GaussianConditioningStatus failure) : this([], [], default) => Status = failure;

    /// <summary>Describes a state before any reading.</summary>
    /// <param name="mean">The mean of the state, of length n.</param>
    /// <param name="covariance">
    /// The n by n covariance of the state. It can be singular, and zero for a state that is known exactly.
    /// </param>
    /// <remarks>
    /// The state copies its inputs. Its variances must be finite, so a state that is completely unknown has no
    /// description here.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// An input is empty, has the wrong shape or has an entry that is not finite. A covariance is too large for an
    /// array, lacks symmetry or is not positive semidefinite within rounding.
    /// </exception>
    public static FilterState Create(ReadOnlySpan<double> mean, in ReadOnlyTensorSpan<double> covariance)
    {
        if (mean.IsEmpty)
        {
            throw new ArgumentException("The state needs at least one entry.", nameof(mean));
        }

        GaussianConditioning.CheckOrder(mean.Length, nameof(covariance));
        return new FilterState(FilterInput.CopyVector(mean, mean.Length),
            FilterInput.CopyCovariance(covariance, mean.Length), default);
    }

    /// <summary>Gets whether the step to this state succeeded, and if not, why.</summary>
    /// <remarks>
    /// The covariances were checked when they were supplied, so <see cref="GaussianConditioningStatus.InvalidCovariance"/>
    /// occurs only if one was at the limit of what rounding explains.
    /// </remarks>
    public GaussianConditioningStatus Status { get; }

    /// <summary>Gets whether the state is available.</summary>
    public bool Succeeded => Status == GaussianConditioningStatus.Success;

    /// <summary>Gets the mean of the state.</summary>
    /// <exception cref="InvalidOperationException">The step to this state failed.</exception>
    public ReadOnlySpan<double> Mean
    {
        get
        {
            EnsureSucceeded();
            return _mean;
        }
    }

    /// <summary>Gets the symmetric covariance of the state.</summary>
    /// <exception cref="InvalidOperationException">The step to this state failed.</exception>
    public ReadOnlyTensorSpan<double> Covariance
    {
        get
        {
            EnsureSucceeded();
            return new ReadOnlyTensorSpan<double>(_covariance, [_mean.Length, _mean.Length]);
        }
    }

    /// <summary>
    /// Gets the natural log of the joint density of every reading so far, including the constant terms. It is zero
    /// before the first reading.
    /// </summary>
    /// <remarks>
    /// This is the sum of <see cref="FilterUpdate.LogDensity"/> over the updates that led here. It is a density per unit
    /// of each reading, so compare it only between models of the same readings in the same units.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The step to this state failed.</exception>
    public double LogLikelihood
    {
        get
        {
            EnsureSucceeded();
            return _logLikelihood.GetSum();
        }
    }

    /// <summary>Moves to the next period, before its readings.</summary>
    /// <param name="transition">How the state moves.</param>
    /// <returns>
    /// The state with mean Fm + a and covariance FPFᵀ + Q, where m and P are the mean and covariance of this one. Its
    /// status is <see cref="GaussianConditioningStatus.LossOfPrecision"/> if a value is too large for a
    /// <see cref="double"/> or rounding leaves a covariance that is not possible.
    /// </returns>
    /// <exception cref="ArgumentException">The transition is for a state of another length.</exception>
    /// <exception cref="InvalidOperationException">The step to this state failed.</exception>
    public FilterState Predict(StateTransition transition)
    {
        ArgumentNullException.ThrowIfNull(transition);
        EnsureSucceeded();
        CheckLength(transition.StateLength, nameof(transition));

        var mean = transition.PredictMean(_mean);
        var covariance = transition.PredictCovariance(_covariance);
        return VectorKernels.AllFinite(mean)
            && GaussianConditioning.IsCovariance(new ReadOnlyTensorSpan<double>(covariance, [mean.Length, mean.Length]))
                ? new FilterState(mean, covariance, _logLikelihood)
                : new FilterState(GaussianConditioningStatus.LossOfPrecision);
    }

    /// <summary>Uses the readings of this period.</summary>
    /// <param name="measurement">How the readings depend on the state.</param>
    /// <param name="observation">
    /// A value for each reading of the measurement. NaN marks a missing one. Its row of the design and of the offset then
    /// has no effect, and nor does its row and column of the error covariance.
    /// </param>
    /// <returns>
    /// The state given these readings and every earlier one, or the reason why there is none. If every reading is
    /// missing, the state and its log likelihood stay the same.
    /// </returns>
    /// <remarks>
    /// If groups of readings in one period have independent errors, you can call this once for each group without a
    /// prediction between them. The final mean, covariance and log likelihood agree apart from rounding. Each update
    /// gives residuals and a log density for its own group, given the groups before it. This can save time because the
    /// cost rises steeply with the number of readings used together.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The measurement is for a state of another length, the observation has another length than the measurement, or a
    /// reading is infinite.
    /// </exception>
    /// <exception cref="InvalidOperationException">The step to this state failed.</exception>
    public FilterUpdate Observe(StateMeasurement measurement, ReadOnlySpan<double> observation)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        EnsureSucceeded();
        CheckLength(measurement.StateLength, nameof(measurement));
        FilterInput.CheckObservation(measurement, observation);

        var count = observation.Length - observation.Count(double.NaN);
        if (count == 0)
        {
            return SkipObservation(observation.ToArray());
        }

        if (count == observation.Length)
        {
            var complete = GaussianConditioning.Linear(_mean, Covariance, measurement.Design, measurement.Offset,
                measurement.ErrorCovariance, observation);
            return Update(complete, observation.Length, []);
        }

        var rows = new int[count];
        var values = new double[count];
        var next = 0;
        for (var i = 0; i < observation.Length; i++)
        {
            if (!double.IsNaN(observation[i]))
            {
                rows[next] = i;
                values[next++] = observation[i];
            }
        }

        var (design, offset, errorCovariance) = measurement.Select(rows);
        var result = GaussianConditioning.Linear(_mean, Covariance,
            new ReadOnlyTensorSpan<double>(design, [count, _mean.Length]), offset,
            new ReadOnlyTensorSpan<double>(errorCovariance, [count, count]), values);
        return Update(result, observation.Length, rows);
    }

    private FilterUpdate Update(GaussianConditioningResult result, int length, ReadOnlySpan<int> rows)
    {
        if (!result.Succeeded)
        {
            return new FilterUpdate(AsPrediction(), result.Status);
        }

        var logLikelihood = _logLikelihood;
        logLikelihood.AddProduct(result.LogDensity, 1);
        if (!double.IsFinite(logLikelihood.GetSum()))
        {
            return new FilterUpdate(AsPrediction(), GaussianConditioningStatus.LossOfPrecision);
        }

        var residual = new double[length];
        if (rows.IsEmpty)
        {
            result.Residual.CopyTo(residual);
        }
        else
        {
            Array.Fill(residual, double.NaN);
            for (var i = 0; i < rows.Length; i++)
            {
                residual[rows[i]] = result.Residual[i];
            }
        }

        var covariance = new double[_covariance.Length];
        result.Covariance.FlattenTo(covariance);
        return new FilterUpdate(AsPrediction(), result.Mean.ToArray(), covariance, logLikelihood, residual,
            result.LogDensity);
    }

    // The arrays never change, so both states can share them.
    internal FilterUpdate SkipObservation(double[] residual) =>
        new(AsPrediction(), _mean, _covariance, _logLikelihood, residual, logDensity: 0);

    // An update refers to its prediction. Drop that reference here, or a chain of updates would keep every earlier one.
    internal FilterState AsPrediction() => this is FilterUpdate ? new FilterState(_mean, _covariance, _logLikelihood) : this;

    internal int Length => _mean.Length;

    internal void EnsureSucceeded()
    {
        if (!Succeeded)
        {
            throw new InvalidOperationException(Status switch
            {
                GaussianConditioningStatus.InvalidCovariance =>
                    "There is no state. The errors cannot have the covariance that was supplied.",
                GaussianConditioningStatus.SingularInnovation =>
                    "There is no state. Part of the observation was certain before it was seen, so it has no density.",
                _ => "There is no state. Double precision cannot give a reliable one for these inputs.",
            });
        }
    }

    private void CheckLength(int length, string name)
    {
        if (length != _mean.Length)
        {
            throw new ArgumentException($"The state has {_mean.Length} entries, but this is for one of {length}.", name);
        }
    }
}
