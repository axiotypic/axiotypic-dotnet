// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Sampling;

namespace Axiotypic.Bayesian.Comparison;

// Kingma and Ba, Algorithm 1, https://arxiv.org/abs/1412.6980. The initial learning rate, discount
// and log-step averaging policy for this experiment are specified in Adam.md.
internal sealed class DiscountedAdam : IStepAdaptation
{
    private const double Beta1 = 0.9;
    private const double Beta2 = 0.999;
    private const double Epsilon = 1e-8;
    private readonly double _target;
    private int _iteration;
    private double _mean;
    private double _secondMoment;
    private double _logStep;
    private double _logAverage;

    internal DiscountedAdam(double initial, double target)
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
        if (_secondMoment == 0 && _mean == 0 && error == 0)
        {
            // Advance the discount clock without rounding a supplied step through exp(log(step)).
            _iteration = t;
            return;
        }

        var mean = Beta1 * _mean + (1 - Beta1) * error;
        var second = Beta2 * _secondMoment + (1 - Beta2) * error * error;
        var correctedMean = mean / (1 - Math.Pow(Beta1, t));
        var correctedSecond = second / (1 - Math.Pow(Beta2, t));
        var logStep = _logStep + Math.Log(2) / Math.Sqrt(t) * correctedMean / (Math.Sqrt(correctedSecond) + Epsilon);
        var step = Math.Exp(logStep);
        if (!double.IsFinite(step) || 0.5 * step == 0)
        {
            throw new InvalidOperationException("The Adam step left the representable range.");
        }

        _iteration = t;
        _mean = mean;
        _secondMoment = second;
        _logStep = logStep;
        _logAverage += Math.Pow(t, -0.75) * (logStep - _logAverage);
        StepSize = step;
        SmoothedStepSize = Math.Exp(_logAverage);
    }
}
