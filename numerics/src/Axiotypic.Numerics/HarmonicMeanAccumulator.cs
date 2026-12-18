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
    private double _tinySum;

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
            _tinySum += s_tinyScale / x;
        }
        else
        {
            _sum += T.CreateChecked(Scale / x);
        }
    }

    public readonly T GetMean(long count)
    {
        if (typeof(T) != typeof(double))
        {
            return T.CreateChecked(count) / _sum;
        }

        var sum = double.CreateChecked(_sum);
        return T.CreateChecked(_tinySum == 0.0
            ? count * Scale / sum
            : count * s_tinyScale / (_tinySum + (sum * (s_tinyScale / Scale))));
    }
}
