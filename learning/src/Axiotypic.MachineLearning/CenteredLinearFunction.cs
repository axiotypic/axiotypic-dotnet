// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// The value for a row is CenterValue + Σ (xⱼ − cⱼ) wⱼ. With centers cⱼ near the means, this keeps the digits that
// Intercept + Σ xⱼ wⱼ would lose if a column varies little around a large value, such as a year.
internal sealed class CenteredLinearFunction
{
    private readonly double[] _centers;
    private readonly double[] _slopes;

    // Takes over both arrays, so the caller must not change them later.
    internal CenteredLinearFunction(double centerValue, double[] centers, double[] slopes)
    {
        CenterValue = centerValue;
        _centers = centers;
        _slopes = slopes;
        var sum = CenteredSum();
        Intercept = sum.GetSum();

        // An exact sum takes finite numbers only. Infinity would shift its integer by about 2³¹ bits. The caller refuses an
        // infinite intercept.
        if (double.IsFinite(Intercept))
        {
            sum.AddProduct(Intercept, -1);
            InterceptRemainder = sum.GetSum();
        }
    }

    internal double CenterValue { get; }
    internal double[] Centers => _centers;
    internal double[] Slopes => _slopes;

    // The value for a row of zeros.
    internal double Intercept { get; }

    // What the intercept loses when it is rounded to a double.
    internal double InterceptRemainder { get; }

    internal double Evaluate(ReadOnlySpan<double> values)
    {
        // Track the size of the terms in the same pass as the dot product, without a centered row buffer.
        var sum = 0.0;
        var magnitude = 0.0;
        var j = 0;
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<double>.Count)
        {
            Vector<double> sums = default, magnitudes = default;
            for (; j <= values.Length - Vector<double>.Count; j += Vector<double>.Count)
            {
                var centered = new Vector<double>(values[j..]) - new Vector<double>(_centers, j);
                var terms = centered * new Vector<double>(_slopes, j);
                sums += terms;
                magnitudes += Vector.Abs(terms);
            }

            sum = Vector.Sum(sums);
            magnitude = Vector.Sum(magnitudes);
        }

        for (; j < values.Length; j++)
        {
            var term = (values[j] - _centers[j]) * _slopes[j];
            sum += term;
            magnitude += Math.Abs(term);
        }

        // As in ScaledLinearSolution, retry when cancellation costs about half the significand. Start from
        // the original values because subtracting the centers can itself have lost the decisive digits.
        sum += CenterValue;
        magnitude += Math.Abs(CenterValue);
        return !double.IsFinite(sum) || (magnitude > 0 && Math.Abs(sum) <= magnitude * (1.0 / (1 << 26)))
            ? EvaluateExactly(values) : sum;
    }

    // Rounds once, at the end. This is far slower than an ordinary sum.
    private double EvaluateExactly(ReadOnlySpan<double> values)
    {
        var sum = CenteredSum();
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(values[j], _slopes[j]);
        }

        return sum.GetSum();
    }

    private ExactProductSum CenteredSum()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(CenterValue, 1);
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(-_centers[j], _slopes[j]);
        }

        return sum;
    }
}
