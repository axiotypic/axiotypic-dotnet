// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

// The comparison replays warm-up as well as the recorded driver. Keep both experimental entry points internal.
[assembly: InternalsVisibleTo("Axiotypic.Bayesian.NutsComparison")]

namespace Axiotypic.Bayesian.Sampling;

// The newest observation has unit weight. All coordinates and both moments have the same weights.
internal struct DiscountedWeights
{
    internal int Count { get; private set; }
    internal double Decay { get; private set; }
    internal double Total { get; private set; }
    private double _squares;

    internal readonly double EffectiveCount => Count == 0 ? 0 : Total * Total / _squares;
    internal readonly double Divisor => Count == 0 ? 0 : Total - _squares / Total;

    internal void Advance()
    {
        Count++;
        Decay = Math.Exp(-3.0 / Count);
        Total = Decay * Total + 1;
        _squares = Decay * Decay * _squares + 1;
    }
}

// One pair per coordinate. A decay of one preserves the original windowed recurrence.
internal struct FisherMoments
{
    private Variation _position;
    private Variation _gradient;

    internal void Add(double position, double gradient, double total, double decay = 1)
    {
        _position.Add(position, total, decay);
        _gradient.Add(gradient, total, decay);
    }

    internal readonly double Estimate(int count) => EstimateWithDivisor(count - 1);

    // Equation 6, https://arxiv.org/pdf/2603.18845. The common sample divisor cancels in the ratio.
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
        private double _mean;
        private double _correction;
        internal double SumSquares { get; private set; }
        internal int Exponent { get; private set; }
        internal readonly double Mean => Math.ScaleB(_mean, Exponent);
        internal readonly double Variance(double divisor) => Math.ScaleB(SumSquares / divisor, 2 * Exponent);

        internal void Add(double value, double total, double decay)
        {
            if (!double.IsFinite(value))
            {
                throw new InvalidOperationException("A Fisher observation must be finite.");
            }

            if (value != 0)
            {
                var exponent = Math.ILogB(value);
                if (exponent > Exponent || (_mean == 0 && SumSquares == 0))
                {
                    var shift = Exponent - exponent;
                    _mean = Math.ScaleB(_mean, shift);
                    _correction = Math.ScaleB(_correction, shift);
                    SumSquares = Math.ScaleB(SumSquares, 2 * shift);
                    Exponent = exponent;
                }

                value = Math.ScaleB(value, -Exponent);
            }

            // With a large offset even a representable change in the observations can move the
            // weighted mean by less than one ulp. Carry the lost part into the next difference.
            var delta = (value - _mean) + _correction;
            var increment = delta / total - _correction;
            var next = _mean + increment;
            _correction = decay == 1 ? 0 : (next - _mean) - increment;
            _mean = next;
            SumSquares = Math.FusedMultiplyAdd(delta, delta * ((total - 1.0) / total), decay * SumSquares);
        }
    }
}
