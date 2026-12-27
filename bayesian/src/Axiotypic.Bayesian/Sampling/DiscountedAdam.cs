// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

// The benchmark runs the recorded sampler and independently replays warm-up with a tuning trace.
[assembly: InternalsVisibleTo("Axiotypic.Bayesian.NutsComparison")]

namespace Axiotypic.Bayesian.Sampling;

internal enum StepOptimizer
{
    Dual,
    Adam,
}

// The step used by the transition and the estimate we would freeze after it. At a metric change we
// discard the old acceptance observation and use the new search result for the next trajectory.
internal readonly record struct StepUpdate(int Iteration, double Step, double Acceptance, double Next, double? Estimate);

// Trial only. Kingma and Ba, Algorithm 1, with the inverse square root schedule used for log steps in
// https://github.com/flatironinstitute/walnuts/blob/main/include/walnuts/adam.hpp.
internal sealed class DiscountedAdam : IStepAdaptation
{
    private const double Beta1 = 0.9;
    private const double Beta2 = 0.999;
    private readonly double _target;
    private double _logStep;
    private double _first;
    private double _second;
    private double _firstPower = 1;
    private double _secondPower = 1;
    private int _iteration;

    internal DiscountedAdam(double initial, double target)
    {
        if (!double.IsFinite(initial) || initial <= 0 || 0.5 * initial == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(initial));
        }

        if (target is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(target));
        }

        _logStep = Math.Log(initial);
        _target = target;
        StepSize = initial;
    }

    public double StepSize { get; private set; }
    public double SmoothedStepSize => StepSize;

    public void Update(double acceptance)
    {
        if (acceptance is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(acceptance));
        }

        // A positive error means too many rejections. Decrease the log step.
        var error = _target - acceptance;
        _first = Beta1 * _first + (1 - Beta1) * error;
        _second = Beta2 * _second + (1 - Beta2) * error * error;
        _firstPower *= Beta1;
        _secondPower *= Beta2;
        var mean = _first / (1 - _firstPower);
        var square = _second / (1 - _secondPower);
        _iteration++;
        _logStep -= 0.5 / Math.Sqrt(_iteration) * mean / (Math.Sqrt(square) + 1e-8);
        StepSize = Math.Exp(_logStep);
    }
}
