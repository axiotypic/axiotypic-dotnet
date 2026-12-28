// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Scale statistics and their derivatives along one run of the diffuse filter.</summary>
internal sealed class LocalLevelProfile
{
    private readonly double _noise;
    private readonly bool _differentiate;
    private readonly double _scoreFactor;
    private double _varianceDerivativePlusOne;
    private double _levelDerivative;
    private ExactProductSum _squares;
    private ExactProductSum _logDeterminant;
    private ExactProductSum _squaresDerivative;
    private ExactProductSum _logDeterminantDerivative;

    private LocalLevelProfile(double change, double noise, bool differentiate)
    {
        _differentiate = differentiate;
        _noise = noise;
        // Move in direction (dQ, dR) = (2, -1). This keeps Q + 2R fixed,
        // avoiding cancellation in the innovation slope near R = 0.
        // Profiling removes scale, so divide by the change in Q/(Q + R).
        var total = change + noise;
        _scoreFactor = total * total / (change + 2 * noise);
    }

    internal int Count { get; private set; }
    internal double Squares => _squares.GetSum();
    internal double LogDeterminant => _logDeterminant.GetSum();
    internal double Scale => _squares.GetSum(Count);

    // Including the diffuse constant keeps this comparable with the fixed fit.
    internal double LogLikelihood =>
        -0.5 * ((Count + 1) * Math.Log(2 * Math.PI) + LogDeterminant + Count * (Math.Log(Scale) + 1));

    internal double Score { get; private set; }

    // Averaging needs the terminal state and the scale statistics from the
    // same pass. Only the maximum likelihood search needs derivatives.
    internal static (LocalLevelProfile Profile, LocalLevelModel Model) Integrate(
        ReadOnlySpan<double> history, double gain) => Run(history, gain * gain, 1 - gain, differentiate: false);

    private static (LocalLevelProfile Profile, LocalLevelModel Model) Run(
        ReadOnlySpan<double> history, double change, double noise, bool differentiate)
    {
        var profile = new LocalLevelProfile(change, noise, differentiate);
        var filter = new LocalLevelForecaster(change, noise, initialLevel: null, initialVariance: 0);
        return (profile, filter.Filter(history, profile));
    }

    internal static LocalLevelProfile Evaluate(ReadOnlySpan<double> history, double gain) =>
        Evaluate(history, gain, 1 - gain);

    internal static LocalLevelProfile Evaluate(ReadOnlySpan<double> history, double gain, double noise,
        LocalLevelScore? precise = null)
    {
        var change = gain * gain;
        var (profile, _) = Run(history, change, noise, differentiate: true);
        var trace = profile._logDeterminantDerivative.GetSum();
        var quadratic = profile._squaresDerivative.GetSum(profile.Scale);
        var slope = trace + quadratic;

        // A rounded zero can either admit a false boundary or stop Brent
        // early. Near a cancellation, recover the score before rounding the
        // innovations and before the change of observation units.
        var cancellation = Math.Abs(slope) <= 1e-5 * Math.Max(1, Math.Abs(trace) + Math.Abs(quadratic));
        profile.Score = change == 0 || noise == 0 || (Math.Min(change, noise) < 0.01 && cancellation)
            ? (precise ?? new LocalLevelScore(history)).Evaluate(change, noise)
            : -0.5 * profile._scoreFactor * slope;
        return profile;
    }

    // The caller passes the prediction and innovation from the shared update,
    // in the original units of this normalized history.
    internal void Add(int steps, double prediction, double residual)
    {
        var innovation = prediction + _noise;
        var standardized = residual / innovation;
        _squares.AddProduct(residual, standardized);
        _logDeterminant.AddProduct(Math.Log(innovation), 1);
        Count++;
        if (!_differentiate)
        {
            return;
        }

        var slope = _varianceDerivativePlusOne + 2.0 * (steps - 1);
        var logSlope = slope / innovation;
        _squaresDerivative.AddProduct(-2 * _levelDerivative, standardized);
        _squaresDerivative.AddProduct(-residual * standardized, logSlope);
        _logDeterminantDerivative.AddProduct(logSlope, 1);

        // With F the innovation variance and h = R/F, K = 1 - h.
        // P = R K starts at R after the diffuse reading, so P' + 1 starts at zero.
        var noiseShare = _noise / innovation;
        var gainSlope = (1 + noiseShare * slope) / innovation;
        _levelDerivative = noiseShare * _levelDerivative + gainSlope * residual;
        _varianceDerivativePlusOne = noiseShare * (2 + noiseShare * slope);
    }
}
