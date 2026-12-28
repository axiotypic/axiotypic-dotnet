// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

// The comparison replays warm-up as well as the recorded driver. Keep both experimental entry points internal.
[assembly: InternalsVisibleTo("Axiotypic.Bayesian.NutsComparison")]

namespace Axiotypic.Bayesian.Sampling;

// One pair per coordinate, with the sample count shared by the whole window.
internal struct FisherMoments
{
    private Variation _position;
    private Variation _gradient;

    internal void Add(double position, double gradient, int count) =>
        Add(position, gradient, new MomentWeights(1, count, count));

    internal void Add(double position, double gradient, MomentWeights weights)
    {
        _position.Add(position, weights);
        _gradient.Add(gradient, weights);
    }

    // Equation 6, https://arxiv.org/pdf/2603.18845. The common sample divisor cancels.
    internal readonly double Estimate(int count) => EstimateWithDivisor(count - 1);

    internal readonly double EstimateWithDivisor(double divisor)
    {
        if (_position.SumSquares == 0)
        {
            return 0; // Only the regularization term survives.
        }

        // Without variation in the score use the ordinary position variance for this coordinate.
        var raw = _gradient.SumSquares == 0
            ? _position.Variance(divisor)
            : Math.ScaleB(Math.Sqrt(_position.SumSquares) / Math.Sqrt(_gradient.SumSquares),
                _position.Exponent - _gradient.Exponent);
        if (!double.IsFinite(raw) || raw <= 0)
        {
            throw new InvalidOperationException("The diagonal Fisher inverse mass is outside the representable range.");
        }

        return raw;
    }

    // Welford's recurrence in units of a power of two. A finite ratio can have two overflowing (or vanishing)
    // sums of squares. Rescale the previous observations when the largest exponent changes.
    internal struct Variation
    {
        private double _origin;
        private double _mean;
        private double _correction;
        internal readonly double Mean => Math.ScaleB(_origin + _mean, Exponent);
        internal readonly double Squares => Math.ScaleB(SumSquares, 2 * Exponent);
        internal readonly double Variance(double divisor) => Math.ScaleB(SumSquares / divisor, 2 * Exponent);
        internal double SumSquares { get; private set; }
        internal int Exponent { get; private set; }

        internal void Add(double value, MomentWeights weights)
        {
            if (!double.IsFinite(value))
            {
                throw new InvalidOperationException("A Fisher observation must be finite.");
            }

            if (value != 0)
            {
                var exponent = Math.ILogB(value);
                if (exponent > Exponent || (_origin == 0 && _mean == 0 && SumSquares == 0))
                {
                    var shift = Exponent - exponent;
                    _origin = Math.ScaleB(_origin, shift);
                    _mean = Math.ScaleB(_mean, shift);
                    _correction = Math.ScaleB(_correction, shift);
                    SumSquares = Math.ScaleB(SumSquares, 2 * shift);
                    Exponent = exponent;
                }

                value = Math.ScaleB(value, -Exponent);
            }

            // The original discounted trial centers at the first observation after scaling.
            if (!weights.Compensated && weights.Total == 1 && weights.Decay != 1)
            {
                _origin = value;
            }

            var delta = value - _origin - _mean;
            if (weights.Compensated)
            {
                // With a large offset the change in the weighted mean can be less than one ulp.
                // Carry the lost part into the next difference.
                delta += _correction;
                var increment = delta / weights.Total - _correction;
                var next = _mean + increment;
                _correction = (next - _mean) - increment;
                _mean = next;
            }
            else
            {
                _mean += delta / weights.Total;
            }

            var fraction = (weights.Total - 1) / weights.Total;
            SumSquares = Math.FusedMultiplyAdd(delta, delta * fraction, weights.Decay * SumSquares);
        }
    }
}
