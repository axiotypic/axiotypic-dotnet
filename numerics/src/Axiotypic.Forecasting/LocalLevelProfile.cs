// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Scale statistics and their derivatives along one run of the diffuse filter.</summary>
internal sealed class LocalLevelProfile
{
    private readonly double _noise;
    private readonly double _total;
    private double _varianceDerivative;
    private double _levelDerivative;
    private ExactProductSum _squares;
    private ExactProductSum _logDeterminant;
    private ExactProductSum _squaresDerivative;
    private ExactProductSum _logDeterminantDerivative;

    private LocalLevelProfile(double change, double noise)
    {
        _noise = noise;
        _total = change + noise;
        // The first diffuse reading fixes the level and leaves variance R.
        _varianceDerivative = -_total;
    }

    internal int Count { get; private set; }
    internal double Squares => _squares.GetSum();
    internal double LogDeterminant => _logDeterminant.GetSum();
    internal double Scale => _squares.GetSum(Count);

    // Including the diffuse constant keeps this comparable with the fixed fit.
    internal double LogLikelihood =>
        -0.5 * ((Count + 1) * Math.Log(2 * Math.PI) + LogDeterminant + Count * (Math.Log(Scale) + 1));

    // Differentiate in Q/(Q + R) at fixed Q + R. Profiling removes the common scale.
    // Unlike the derivative in the steady-state gain, this detects the slope at Q = 0.
    internal double Score => -0.5 * (_logDeterminantDerivative.GetSum() + _squaresDerivative.GetSum(Scale));

    internal static LocalLevelProfile Evaluate(ReadOnlySpan<double> history, double gain)
    {
        var change = gain * gain;
        var noise = 1 - gain;
        var profile = new LocalLevelProfile(change, noise);
        var filter = new LocalLevelForecaster(change, noise, initialLevel: null, initialVariance: 0);
        filter.Filter(history, profile);
        return profile;
    }

    // The caller passes the prediction and innovation from the shared update,
    // in the original units of this normalized history.
    internal void Add(int steps, double prediction, double residual)
    {
        var innovation = prediction + _noise;
        var slope = _varianceDerivative + steps * _total;
        var logSlope = (slope - _total) / innovation;
        var standardized = residual / innovation;
        _squares.AddProduct(residual, standardized);
        _logDeterminant.AddProduct(Math.Log(innovation), 1);
        _squaresDerivative.AddProduct(-2 * _levelDerivative, standardized);
        _squaresDerivative.AddProduct(-residual * standardized, logSlope);
        _logDeterminantDerivative.AddProduct(logSlope, 1);
        Count++;

        // Only propagate sensitivities. Form both shares directly to keep small complements.
        var stateShare = prediction / innovation;
        var noiseShare = _noise / innovation;
        var gainSlope = (noiseShare * slope + stateShare * _total) / innovation;
        _levelDerivative = noiseShare * _levelDerivative + gainSlope * residual;
        _varianceDerivative = noiseShare * noiseShare * slope - stateShare * stateShare * _total;
    }
}
