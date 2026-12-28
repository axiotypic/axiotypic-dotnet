// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

internal enum GainPrior
{
    Uniform,
    BetaTwo,
    BetaHalf,
}

/// <summary>The frozen pilot and the uniform component in the same coordinate.</summary>
internal sealed class LocalLevelProposal
{
    private const int Intervals = 256;
    private readonly double[] _knots = new double[Intervals + 1];
    private readonly double[] _density = new double[Intervals + 1];
    private readonly double[] _mass = new double[Intervals + 1];
    private readonly GainPrior _prior;

    internal LocalLevelProposal(ReadOnlySpan<double> values, GainPrior prior)
    {
        _prior = prior;
        var largest = double.NegativeInfinity;
        for (var i = 0; i <= Intervals; i++)
        {
            // Cluster gain knots near the two variance boundaries.
            var t = (double)i / Intervals;
            var x = prior == GainPrior.BetaHalf ? t : SineSquared(t);
            _knots[i] = x;
            var gain = Gain(x);
            var (profile, _) = LocalLevelProfile.Integrate(values, gain);
            _density[i] = LogTarget(profile, gain);
            largest = Math.Max(largest, _density[i]);
        }

        for (var i = 0; i <= Intervals; i++)
        {
            _density[i] = Math.Exp(_density[i] - largest);
        }

        var area = Integrate();
        for (var i = 0; i <= Intervals; i++)
        {
            _density[i] = 0.2 + 0.8 * _density[i] / area;
        }

        Integrate();
    }

    private double Integrate()
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 1; i <= Intervals; i++)
        {
            sum.Add(0.5 * (_density[i - 1] + _density[i]) * (_knots[i] - _knots[i - 1]));
            _mass[i] = sum.GetSum();
        }

        return _mass[Intervals];
    }

    private static double SineSquared(double x)
    {
        var sine = double.SinPi(0.5 * x);
        return sine * sine;
    }

    // For Beta(1/2, 1/2) integrate in x with a = sin²(πx/2).
    // Its Jacobian π√(a(1-a)) cancels the entire prior, even at the limits.
    private double Gain(double x) => _prior == GainPrior.BetaHalf ? SineSquared(x) : x;

    internal double LogTarget(LocalLevelProfile profile, double gain)
    {
        var logPrior = _prior == GainPrior.BetaTwo ? Math.Log(6 * gain * (1 - gain)) : 0;
        return logPrior - 0.5 * (profile.LogDeterminant + profile.Count * Math.Log(profile.Squares));
    }

    internal (double Gain, double Density) At(double probability)
    {
        var target = probability * _mass[Intervals];
        var index = Array.BinarySearch(_mass, target);
        var left = index < 0 ? ~index - 1 : Math.Min(index, Intervals - 1);
        var width = _knots[left + 1] - _knots[left];
        var start = _density[left];
        var change = _density[left + 1] - start;
        // Invert the trapezoid area without subtracting nearly equal roots.
        var area = (target - _mass[left]) / width;
        var fraction = 2 * area / (start + Math.Sqrt(Math.Max(0, start * start + 2 * change * area)));
        fraction = Math.Clamp(fraction, 0, 1);
        var x = Math.FusedMultiplyAdd(width, fraction, _knots[left]);
        var density = Math.FusedMultiplyAdd(change, fraction, start);
        return (Gain(x), density / _mass[Intervals]);
    }
}
