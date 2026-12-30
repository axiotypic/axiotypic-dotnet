// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

// The reverse order is determined by the forward order. Treat their average change as one observation
// so the sample size counts independent pairs. Keep running totals for one input in one query.
internal struct PairMoments
{
    private CompensatedTotal _total;
    private double _scale;
    private double _squares;

    internal void Add((double Center, double Remainder) value, int count)
    {
        if (count > 1)
        {
            // Welford's update adds (count - 1) / count times the squared distance to the previous mean.
            // Scale the distances before squaring so even a change near double.MaxValue has a finite error.
            var (mean, tail) = _total.Mean(count - 1);
            var delta = (value.Center - mean) + (value.Remainder - tail);
            if (delta != 0)
            {
                var scale = double.IsFinite(delta) ? Math.Abs(delta) : Math.Max(Math.Abs(value.Center), Math.Abs(mean));
                if (_scale < scale)
                {
                    var ratio = _scale / scale;
                    _squares *= ratio * ratio;
                    _scale = scale;
                }

                var distance = double.IsFinite(delta) ? delta / _scale : value.Center / _scale - mean / _scale;
                _squares += distance * distance * ((count - 1.0) / count);
            }
        }

        _total.Add(value);
    }

    internal readonly double Mean(int count) => _total.DivideBy(count);

    // The deviations are measured in units of _scale. Divide their sum of squares by count - 1
    // for the sample variance. Averaging count independent pairs divides that variance by count.
    // Take the square root and restore the score units. The caller requires at least two pairs.
    internal readonly double StandardError(int count) => _scale * Math.Sqrt(_squares / (count - 1) / count);
}
