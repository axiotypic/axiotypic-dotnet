// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Conditioning;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>What is known about a state after the readings of a period, and how far they were from the prediction.</summary>
/// <inheritdoc cref="FilterState" path="/remarks"/>
public sealed class FilterUpdate : FilterState
{
    private readonly double[] _residual;
    private readonly double _logDensity;

    internal FilterUpdate(FilterState prediction, double[] mean, double[] covariance, in ExactProductSum logLikelihood,
        double[] residual, double logDensity) : base(mean, covariance, logLikelihood)
    {
        Prediction = prediction;
        _residual = residual;
        _logDensity = logDensity;
    }

    internal FilterUpdate(FilterState prediction, GaussianConditioningStatus failure) : base(failure)
    {
        Prediction = prediction;
        _residual = [];
    }

    /// <summary>Gets the state before these readings. It is available even if the update failed.</summary>
    /// <remarks>If the prediction itself failed, its status is the same as the status here.</remarks>
    public FilterState Prediction { get; }

    /// <summary>
    /// Gets each reading minus the value predicted for it, in the units of the reading. The entry of a missing reading is
    /// NaN. These differences are also called innovations.
    /// </summary>
    /// <remarks>It is empty for a period without a measurement.</remarks>
    /// <exception cref="InvalidOperationException">The update failed.</exception>
    public ReadOnlySpan<double> Residual
    {
        get
        {
            EnsureSucceeded();
            return _residual;
        }
    }

    /// <summary>
    /// Gets the natural log of the joint density that the prediction gave to the readings of this period, including the
    /// constant term. It covers only the readings that are present, and is zero if there are none.
    /// </summary>
    /// <exception cref="InvalidOperationException">The update failed.</exception>
    public double LogDensity
    {
        get
        {
            EnsureSucceeded();
            return _logDensity;
        }
    }
}
