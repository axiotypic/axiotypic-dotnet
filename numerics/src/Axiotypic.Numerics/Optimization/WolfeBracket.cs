// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Chooses and judges the trial steps of a line search with the strong Wolfe conditions.</summary>
/// <remarks>
/// The bracketing follows Algorithms 3.5 and 3.6 of
/// <see href="https://doi.org/10.1007/978-0-387-40065-5">Nocedal and Wright (2006)</see>.
/// Every slope is the directional derivative divided by the same positive divisor.
/// Near a minimum the change in the loss can be smaller than its rounding error. The slopes then replace the values, as in
/// the approximate Wolfe conditions of <see href="https://doi.org/10.1137/030601880">Hager and Zhang (2005)</see>.
/// </remarks>
internal struct WolfeBracket(double value, double slope, double divisor, double limit, double step)
{
    private const double Decrease = 1e-4;
    private const double Curvature = 0.9;

    // The largest change in the loss that can be rounding error. A plain sum of n terms with the same sign has a relative
    // error of at most about 2^-53 n (Higham, 2002, section 4.2, https://doi.org/10.1137/1.9780898718027). The errors mostly
    // cancel if the terms vary, but not if they repeat, as with a yes or no predictor. This allowance covers the
    // difference of two sums of up to 2^22 terms. Hager and Zhang allow 1e-6 of the loss.
    private readonly double _roundoff = Math.ScaleB(Math.Abs(value), -30);

    // Low is the best sufficient-decrease step so far. Its derivative points toward
    // high, which can lie on either side of low after a slope reversal.
    private Sample _low = new(0, value, slope, Unresolved: true);
    private Sample _high = new(double.NaN, double.NaN, double.NaN, Unresolved: false);
    private double _width = double.PositiveInfinity;
    private bool _haveFiniteTrial;

    /// <summary>The next step to try.</summary>
    public double Step { get; private set; } = step;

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

        // The predicted reduction must be small too, so that a step that should have reduced the loss by
        // more than its rounding error cannot pass here. For a quadratic the mean of the two slopes gives
        // the exact change, so this slope test is then the same as the test of the values.
        var unresolved = finite && -slope * Step * divisor <= _roundoff && Math.Abs(trialValue - value) <= _roundoff;
        var sufficient = unresolved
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
        var sample = new Sample(Step, trialValue, trialSlope, unresolved);
        var comparable = _low.Step > 0 && !(unresolved && _low.Unresolved);
        if (!finite || !sufficient || (comparable && trialValue >= _low.Value))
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

        // Use the zero of the line through the two slopes if the values differ only by rounding error.
        var linear = _low.Slope * signed * divisor;
        var fraction = _low.Unresolved && _high.Unresolved
            ? _low.Slope / (_low.Slope - _high.Slope)
            : -0.5 * linear / (_high.Value - _low.Value - linear);
        var bisect = _width > 0.66 * previous || !double.IsFinite(fraction);
        return _low.Step + signed * (bisect ? 0.5 : Math.Clamp(fraction, 0.1, 0.9));
    }

    private readonly record struct Sample(double Step, double Value, double Slope, bool Unresolved);
}
