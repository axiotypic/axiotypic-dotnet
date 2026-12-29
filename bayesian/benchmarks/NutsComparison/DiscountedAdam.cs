// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Kingma and Ba, Algorithm 1, https://arxiv.org/abs/1412.6980. The initial learning rate, discount
// and final step policies are specified in Adam.md and FinalStep.md.
internal sealed class DiscountedAdam : IStepAdaptation
{
    private const double Beta1 = 0.9;
    private const double Beta2 = 0.999;
    private const double Epsilon = 1e-8;
    private readonly double _target;
    private readonly StepProtocol _protocol;
    private double _firstPower = 1;
    private double _secondPower = 1;
    private int _iteration;
    private double _mean;
    private double _secondMoment;
    private double _logStep;
    private double _logAverage;

    internal DiscountedAdam(double initial, double target, StepProtocol protocol = StepProtocol.Smoothed)
    {
        if (!double.IsFinite(initial) || 0.5 * initial <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(initial));
        }

        if (target is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(target));
        }

        _target = target;
        _protocol = protocol;
        _logStep = _logAverage = Math.Log(initial);
        StepSize = SmoothedStepSize = initial;
    }

    public double StepSize { get; private set; }
    public double SmoothedStepSize { get; private set; }

    public void Update(double acceptance)
    {
        if (acceptance is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(acceptance));
        }

        // Excess acceptance permits a larger step. The first update moves at most one step-search doubling.
        var t = _iteration + 1;
        var error = acceptance - _target;
        if (_protocol == StepProtocol.Smoothed && _secondMoment == 0 && _mean == 0 && error == 0)
        {
            // Advance the discount clock without rounding a supplied step through exp(log(step)).
            _iteration = t;
            return;
        }

        var mean = Beta1 * _mean + (1 - Beta1) * error;
        var second = Beta2 * _secondMoment + (1 - Beta2) * error * error;
        // Preserve each trial's rounding of the bias corrections so the seeded paths replay exactly.
        var last = _protocol == StepProtocol.Final;
        var firstPower = last ? _firstPower * Beta1 : Math.Pow(Beta1, t);
        var secondPower = last ? _secondPower * Beta2 : Math.Pow(Beta2, t);
        var correctedMean = mean / (1 - firstPower);
        var correctedSecond = second / (1 - secondPower);
        var rate = (last ? 0.5 : Math.Log(2)) / Math.Sqrt(t);
        var logStep = _logStep + rate * correctedMean / (Math.Sqrt(correctedSecond) + Epsilon);
        var step = Math.Exp(logStep);
        if (!double.IsFinite(step) || 0.5 * step == 0)
        {
            throw new InvalidOperationException("The Adam step left the representable range.");
        }

        _iteration = t;
        _firstPower = firstPower;
        _secondPower = secondPower;
        _mean = mean;
        _secondMoment = second;
        _logStep = logStep;
        StepSize = step;
        if (last)
        {
            SmoothedStepSize = step;
            return;
        }

        _logAverage += Math.Pow(t, -0.75) * (logStep - _logAverage);
        SmoothedStepSize = Math.Exp(_logAverage);
    }
}
