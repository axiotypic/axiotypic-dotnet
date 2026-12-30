// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// The value for a row is CenterValue + CenterRemainder + Σ (xⱼ − cⱼ) wⱼ. With centers cⱼ near the means, this keeps the
// digits that Intercept + Σ xⱼ wⱼ would lose if a column varies little around a large value, such as a year.
internal sealed class CenteredLinearFunction
{
    private readonly double[] _centers;
    private readonly double[] _slopes;

    // Takes over both arrays, so the caller must not change them later. The center remainder is what the center value loses
    // when it is rounded to a double. It can decide a prediction if the values vary little around a large one.
    internal CenteredLinearFunction(double centerValue, double[] centers, double[] slopes, double centerRemainder = 0)
    {
        CenterValue = centerValue;
        CenterRemainder = centerRemainder;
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
    internal double CenterRemainder { get; }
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
        sum = sum + CenterRemainder + CenterValue;
        magnitude += Math.Abs(CenterRemainder) + Math.Abs(CenterValue);
        return !double.IsFinite(sum) || (magnitude > 0 && Math.Abs(sum) <= magnitude * (1.0 / (1 << 26)))
            ? EvaluateExactly(values) : sum;
    }

    // Rounds once, at the end. This is far slower than an ordinary sum.
    private double EvaluateExactly(ReadOnlySpan<double> values)
    {
        var sum = CenteredSum();
        sum.Add(ExactDotProduct.Compute(values, _slopes));
        return sum.GetSum();
    }

    private ExactProductSum CenteredSum()
    {
        // This adds up the products in storage of a fixed size. ExactProductSum.AddProduct would allocate for each one.
        var sum = ExactDotProduct.Compute(_centers, _slopes);
        sum.Multiply(-1);
        sum.AddProduct(CenterValue, 1);
        sum.AddProduct(CenterRemainder, 1);
        return sum;
    }
}
