// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

internal struct GeometricMeanAccumulator<T>() where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
{
    private FloatingPointSummation<double> _logs = new(SummationCompensation.KahanBabushkaNeumaier);
    private T _sum = T.Zero;

    public void Add(T value)
    {
        if (typeof(T) == typeof(double))
        {
            _logs.Add(Math.Log(double.CreateChecked(value)));
        }
        else
        {
            _sum += T.Log(value);
        }
    }

    public readonly T GetMean(long count)
    {
        if (typeof(T) != typeof(double))
        {
            return T.Exp(_sum / T.CreateChecked(count));
        }

        // Rounding the average logarithm up by even one ulp can overflow the exponential.
        var log = _logs.GetSum() / count;
        var result = Math.Exp(log);
        return T.CreateChecked(double.IsFinite(log) ? Math.Min(result, double.MaxValue) : result);
    }
}
