// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

internal struct HarmonicMeanAccumulator<T>() where T : struct, IFloatingPoint<T>
{
    // Scale ordinary reciprocals up so that even 1 / double.MaxValue retains its precision.
    // Scale very small inputs' reciprocals down so that up to long.MaxValue of them fit.
    private const double Scale = 1L << 32;
    private static readonly double s_tinyScale = double.ScaleB(1.0, -128);
    private static readonly double s_threshold = double.ScaleB(1.0, -900);

    private T _sum = T.Zero;
    private FloatingPointSummation<double> _ordinary = new(SummationCompensation.KahanBabushkaNeumaier);
    private FloatingPointSummation<double> _tiny = new(SummationCompensation.KahanBabushkaNeumaier);

    public void Add(T value)
    {
        if (typeof(T) != typeof(double))
        {
            _sum += T.One / value;
            return;
        }

        var x = double.CreateChecked(value);
        if (Math.Abs(x) < s_threshold)
        {
            _tiny.Add(s_tinyScale / x);
        }
        else
        {
            _ordinary.Add(Scale / x);
        }
    }

    public readonly T GetMean(long count)
    {
        if (typeof(T) != typeof(double))
        {
            return T.CreateChecked(count) / _sum;
        }

        // Combine the two scales before rounding away the correction. Large reciprocals
        // of opposite signs can cancel exactly, leaving only that correction.
        var tiny = _tiny.GetSum();
        var rescaled = tiny * (Scale / s_tinyScale);
        if (double.IsFinite(rescaled))
        {
            var ordinary = _ordinary;
            ordinary.Add(rescaled);
            return T.CreateChecked(count * Scale / ordinary.GetSum());
        }

        // At this magnitude the ordinary subtotal cannot cancel the tiny-input subtotal.
        var sum = tiny + (_ordinary.GetSum() * (s_tinyScale / Scale));
        return T.CreateChecked(count * s_tinyScale / sum);
    }
}
