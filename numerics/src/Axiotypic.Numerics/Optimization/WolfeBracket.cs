// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Chooses and judges the trial steps of a line search with the strong Wolfe conditions.</summary>
/// <remarks>
/// The bracketing follows Algorithms 3.5 and 3.6 of
/// <see href="https://doi.org/10.1007/978-0-387-40065-5">Nocedal and Wright (2006)</see>.
/// Every slope is the directional derivative divided by the same positive divisor.
/// If rounding can hide the change in the loss, the slopes replace it, as in the approximate Wolfe conditions of
/// <see href="https://doi.org/10.1137/030601880">Hager and Zhang (2005)</see>.
/// </remarks>
internal struct WolfeBracket(double value, double slope, double divisor, double limit, double step)
{
    private const double Decrease = 1e-4;
    private const double Curvature = 0.9;

    // Limits for a step whose decrease rounding may hide, as powers of two relative to the loss. The rounding
    // error of a plain sum grows with the number of terms, so the observed change needs a wide limit. The predicted
    // decrease comes from the gradient, so that error does not affect it. A tighter limit there stops a large
    // constant in the loss from hiding a real increase.
    private const int PredictedLimit = -46;
    private const int ObservedLimit = -40;

    // Low is the best sufficient-decrease step so far. Its derivative points toward
    // high, which can lie on either side of low after a slope reversal.
    private Sample _low = new(0, value, slope, 0);
    private Sample _high = new(double.NaN, double.NaN, double.NaN, double.NaN);
    private double _width = double.PositiveInfinity;
    private bool _haveFiniteTrial;

    /// <summary>The next step to try.</summary>
    public double Step { get; private set; } = step;

    /// <summary>Whether rounding can hide the change in the loss at the last trial.</summary>
    public bool Hidden { get; private set; }

    /// <summary>The status of a search that has used all its trials.</summary>
    public readonly SolverStatus Failure =>
        _haveFiniteTrial ? SolverStatus.LineSearchFailed : SolverStatus.NonFiniteValue;

    /// <summary>Judges the trial at <see cref="Step"/> and chooses the next one.</summary>
    /// <returns>
    /// <see cref="SolverStatus.Converged"/> to accept the trial, <see cref="SolverStatus.Stagnation"/>
    /// if no other step is left, or null to continue.
    /// </returns>
    public SolverStatus? Advance(double trialValue, double trialSlope, double trialNorm)
    {
        var finite = double.IsFinite(trialValue) && double.IsFinite(trialSlope) && double.IsFinite(trialNorm);
        _haveFiniteTrial |= finite;
        // A small fraction of a subnormal slope can round to zero even when
        // the step is large enough to produce a measurable decrease.
        var rate = Decrease * slope;
        var normalRate = double.IsNormal(rate);
        var change = normalRate ? rate * Step : Decrease * (slope * Step);
        var size = Math.Abs(value);
        Hidden = finite && -slope * Step * divisor <= Math.ScaleB(size, PredictedLimit) &&
            Math.Abs(trialValue - value) <= Math.ScaleB(size, ObservedLimit);

        // Near a minimum the loss is close to a quadratic along the step, and then its change is the step times the
        // mean of the two slopes. They have far less rounding error than the difference between two losses.
        var estimate = Hidden ? 0.5 * (slope + trialSlope) * Step * divisor : double.NaN;
        var sufficient = Hidden
            ? trialSlope <= (2 * Decrease - 1) * slope
            : trialValue <= value + change * divisor;

        // At the last feasible step the derivative may still be negative.
        // Away from that endpoint require the strong Wolfe curvature test.
        // Compare the ratio for tiny slopes so 0.9 times the original magnitude
        // cannot round back to that magnitude and accept a linear objective.
        var flatter = normalRate
            ? Math.Abs(trialSlope) <= -Curvature * slope
            : Math.Abs(trialSlope / slope) <= Curvature;
        if (finite && sufficient && (flatter || (Step == limit && trialSlope < 0)))
        {
            return SolverStatus.Converged;
        }

        var bracketed = !double.IsNaN(_high.Step);
        var sample = new Sample(Step, trialValue, trialSlope, estimate);
        if (!finite || !sufficient || (_low.Step > 0 && Rise(_low, sample) >= 0))
        {
            _high = sample;
            bracketed = true;
        }
        else
        {
            // Compare signs directly. Multiplication can round a negative product to zero.
            var reversed = bracketed && _high.Step < _low.Step;
            if (reversed ? trialSlope <= 0 : trialSlope >= 0)
            {
                _high = _low;
                bracketed = true;
            }

            _low = sample;
        }

        Step = bracketed ? Interpolate() : Math.Min(2 * Step, Math.Min(limit, double.MaxValue));
        return Step == _low.Step || Step == _high.Step ? SolverStatus.Stagnation : null;
    }

    // Fit a quadratic to the two values and the slope at low, where the divisor restores the scale of the
    // slope. A steep value at high puts every vertex next to low, so the bracket would shrink by only a
    // tenth each time. Bisect instead when it has barely shrunk. A value that is not finite gives no
    // curvature. Bisect then too, unless this search has found no sufficient decrease yet. The domain may
    // then be far smaller than the step, so divide by ten.
    private double Interpolate()
    {
        var previous = _width;
        var signed = _high.Step - _low.Step;
        _width = Math.Abs(signed);
        if (!double.IsFinite(_high.Value))
        {
            return _low.Step + signed * (_low.Step == 0 ? 0.1 : 0.5);
        }

        var linear = _low.Slope * signed * divisor;
        var fraction = -0.5 * linear / (Rise(_low, _high) - linear);
        var bisect = _width > 0.66 * previous || !double.IsFinite(fraction);
        return _low.Step + signed * (bisect ? 0.5 : Math.Clamp(fraction, 0.1, 0.9));
    }

    private static double Rise(Sample from, Sample to) =>
        double.IsNaN(from.Estimate) || double.IsNaN(to.Estimate) ? to.Value - from.Value : to.Estimate - from.Estimate;

    // The estimate is the change in the loss since the start that the slopes give, or NaN if the loss shows it.
    private readonly record struct Sample(double Step, double Value, double Slope, double Estimate);
}
