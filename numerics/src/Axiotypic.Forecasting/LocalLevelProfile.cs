// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Scale statistics and their derivatives along one run of the diffuse filter.</summary>
internal sealed class LocalLevelProfile
{
    private readonly double _noise;
    private readonly double _scoreFactor;
    private double _varianceDerivativePlusOne;
    private double _levelDerivative;
    private ExactProductSum _squares;
    private ExactProductSum _logDeterminant;
    private ExactProductSum _squaresDerivative;
    private ExactProductSum _logDeterminantDerivative;

    private LocalLevelProfile(double change, double noise)
    {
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

    internal static LocalLevelProfile Evaluate(ReadOnlySpan<double> history, double gain) =>
        Evaluate(history, gain, 1 - gain);

    internal static LocalLevelProfile Evaluate(ReadOnlySpan<double> history, double gain, double noise)
    {
        var change = gain * gain;
        var profile = new LocalLevelProfile(change, noise);
        var filter = new LocalLevelForecaster(change, noise, initialLevel: null, initialVariance: 0);
        filter.Filter(history, profile);
        profile.Score = gain == 0 ? ConstantLevelScore(history, profile.Count + 1) :
            -0.5 * profile._scoreFactor * (profile._logDeterminantDerivative.GetSum() +
                profile._squaresDerivative.GetSum(profile.Scale));
        return profile;
    }

    // At Q = 0 the fitted level is the mean. A change after i readings
    // contributes the squared cumulative centered residual and i(n-i)/n
    // to the quadratic and trace terms of the score. Keep the factor n
    // in each residual so a stationary boundary gives exactly zero.
    private static double ConstantLevelScore(ReadOnlySpan<double> history, int n)
    {
        var total = new ExactProductSum();
        foreach (var value in history)
        {
            if (!double.IsNaN(value))
            {
                total.AddProduct(value, -1);
            }
        }

        var prefix = new ExactProductSum();
        var squares = new ExactProductSum();
        var quadratic = new ExactProductSum();
        var trace = new ExactProductSum();
        var count = 0;
        var previous = 0;
        for (var row = 0; row < history.Length; row++)
        {
            if (double.IsNaN(history[row]))
            {
                continue;
            }

            var term = prefix;
            term.Multiply(prefix);
            term.Multiply(row - previous);
            quadratic.Add(term);
            term = default;
            term.AddProduct(count, n - count);
            term.Multiply(row - previous);
            trace.Add(term);

            var residual = total;
            residual.AddProduct(n, history[row]);
            prefix.Add(residual);
            residual.Multiply(residual);
            squares.Add(residual);
            previous = row;
            count++;
        }

        quadratic.Multiply(n);
        quadratic.Multiply(n - 1);
        trace.Multiply(squares);
        trace.Multiply(-1);
        quadratic.Add(trace);
        squares.Multiply(2.0 * n);
        return quadratic.GetSum(squares);
    }

    // The caller passes the prediction and innovation from the shared update,
    // in the original units of this normalized history.
    internal void Add(int steps, double prediction, double residual)
    {
        var innovation = prediction + _noise;
        var slope = _varianceDerivativePlusOne + 2.0 * (steps - 1);
        var logSlope = slope / innovation;
        var standardized = residual / innovation;
        _squares.AddProduct(residual, standardized);
        _logDeterminant.AddProduct(Math.Log(innovation), 1);
        _squaresDerivative.AddProduct(-2 * _levelDerivative, standardized);
        _squaresDerivative.AddProduct(-residual * standardized, logSlope);
        _logDeterminantDerivative.AddProduct(logSlope, 1);
        Count++;

        // With F the innovation variance and h = R/F, K = 1 - h.
        // P = R K starts at R after the diffuse reading, so P' + 1 starts at zero.
        var noiseShare = _noise / innovation;
        var gainSlope = (1 + noiseShare * slope) / innovation;
        _levelDerivative = noiseShare * _levelDerivative + gainSlope * residual;
        _varianceDerivativePlusOne = noiseShare * (2 + noiseShare * slope);
    }
}
