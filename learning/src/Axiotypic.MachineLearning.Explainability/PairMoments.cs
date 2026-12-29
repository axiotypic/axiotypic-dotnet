// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

// One observation is the average of a forward and a reverse change, never either change on its own.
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

    internal readonly double StandardError(int count) => _scale * Math.Sqrt(_squares / (count - 1) / count);
}
