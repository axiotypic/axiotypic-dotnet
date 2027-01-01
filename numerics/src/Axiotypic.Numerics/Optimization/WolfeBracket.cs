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
/// The gain is how far the whole minimization has lowered the loss before this search.
/// </remarks>
internal struct WolfeBracket(double value, double gain, double slope, double divisor, double limit, double step)
{
    private const double Decrease = 1e-4;
    private const double Curvature = 0.9;

    // The largest change in the loss that can be rounding error. A plain sum of n terms with the same sign has a relative
    // error of at most about 2^-53 n (Higham, 2002, section 4.2, https://doi.org/10.1137/1.9780898718027). The errors mostly
    // cancel if the terms vary, but not if they repeat, as with a yes or no predictor. This allowance covers the
    // difference of two sums of up to 2^22 terms. Hager and Zhang allow 1e-6 of the loss.
    private readonly double _roundoff = Math.ScaleB(Math.Abs(value), -30);

    // Accept an increase up to this size without another evaluation to check it.
    private readonly double _negligible = Math.ScaleB(Math.Abs(value), -46);

    // The largest predicted reduction that rounding error can hide. A large constant in the loss makes the allowance above
    // larger than every real change. Rounding matters only late in a minimization, when a step promises far less than the
    // steps before it gained, so limit the prediction to 1/64 of the gain. A search can also start at the minimum, with
    // no gain yet, so always permit a negligible prediction.
    private readonly double _hidden = Math.Max(Math.ScaleB(Math.Abs(value), -46),
        Math.Min(Math.ScaleB(Math.Abs(value), -30), gain / 64));

    // Low is the best sufficient-decrease step so far. Its derivative points toward
    // high, which can lie on either side of low after a slope reversal.
    private Sample _low = new(0, value, slope, Unresolved: true);
    private Sample _high = new(double.NaN, double.NaN, double.NaN, Unresolved: false);
    private double _width = double.PositiveInfinity;
    private bool _haveFiniteTrial;
    private Sample _held;

    /// <summary>The next step to try.</summary>
    public double Step { get; private set; } = step;

    /// <summary>
    /// Whether <see cref="Step"/> is only a check on the trial before it, which the caller must keep. If the check passes,
    /// <see cref="Advance"/> accepts the kept trial, and this stays true.
    /// </summary>
    public bool Checking { get; private set; }

    /// <summary>The status of a search that has used all its trials.</summary>
    public readonly SolverStatus Failure =>
        _haveFiniteTrial ? SolverStatus.LineSearchFailed : SolverStatus.NonFiniteValue;

    /// <summary>Judges the trial at <see cref="Step"/> and chooses the next one.</summary>
    /// <returns>
    /// <see cref="SolverStatus.Converged"/> to accept the trial, or the kept one if <see cref="Checking"/> is
    /// true, <see cref="SolverStatus.Stagnation"/>
    /// if no other step is left, or null to continue.
    /// </returns>
    public SolverStatus? Advance(double trialValue, double trialSlope, double trialNorm)
    {
        var finite = double.IsFinite(trialValue) && double.IsFinite(trialSlope) && double.IsFinite(trialNorm);
        _haveFiniteTrial |= finite;
        if (Checking)
        {
            if (finite && Decreases(trialSlope, _held.Slope))
            {
                return SolverStatus.Converged;
            }

            // The rise is real. Continue between the best step and the rejected one.
            Checking = false;
            _high = _held;
            if (Step <= _low.Step)
            {
                return Next(bracketed: true);
            }
        }

        // A small fraction of a subnormal slope can round to zero even when
        // the step is large enough to produce a measurable decrease.
        var rate = Decrease * slope;
        var normalRate = double.IsNormal(rate);
        var change = normalRate ? rate * Step : Decrease * (slope * Step);

        // The predicted reduction must be small too, so that a step that should have reduced the loss by
        // more than its rounding error cannot pass here. For a quadratic the mean of the two slopes gives
        // the exact change, so this slope test is then the same as the test of the values.
        var unresolved = finite && -slope * Step * divisor <= _hidden && Math.Abs(trialValue - value) <= _roundoff;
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
        var sample = new Sample(Step, trialValue, trialSlope, unresolved);
        if (finite && sufficient && (flatter || (Step == limit && trialSlope < 0)))
        {
            // Two flat ends do not show that the loss fell between them. The trial can be at a maximum.
            // If the loss rose, a third slope halfway tells rounding error from a real increase.
            var half = 0.5 * Step;
            if (!unresolved || trialValue - value <= _negligible || (half == _low.Step && Decreases(_low.Slope, trialSlope)))
            {
                return SolverStatus.Converged;
            }

            if (half != _low.Step)
            {
                _held = sample;
                Checking = true;
                Step = half;
                return null;
            }

            sufficient = false;
        }

        var bracketed = !double.IsNaN(_high.Step);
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

        return Next(bracketed);
    }

    private SolverStatus? Next(bool bracketed)
    {
        Step = bracketed ? Interpolate() : Math.Min(2 * Step, Math.Min(limit, double.MaxValue));
        return Step == _low.Step || Step == _high.Step ? SolverStatus.Stagnation : null;
    }

    // Simpson's rule gives the change in the loss from the slopes at the start, halfway and at the trial. It is exact for
    // polynomials of degree four or less, and has none of the rounding error of the loss. A long step can cross several
    // bends that three slopes do not show. Close to a minimum the slopes lie near a line, so require that too.
    private readonly bool Decreases(double middle, double end) =>
        slope / 6 + middle / 1.5 + end / 6 <= Decrease * slope && Math.Abs(middle - 0.5 * (slope + end)) <= -0.1 * slope;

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
