// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

        // This adds up the products in storage of a fixed size. ExactProductSum.AddProduct would allocate for each one.
        var sum = ExactDotProduct.Compute(centers, slopes);
        sum.Multiply(-1);
        sum.AddProduct(centerValue, 1);
        sum.AddProduct(centerRemainder, 1);
        ExactIntercept = sum;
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

    // What the intercept loses when it is rounded to a double. This is rounded too, so the two can still differ from the
    // exact intercept.
    internal double InterceptRemainder { get; }

    // The value for a row of zeros, without rounding.
    internal ExactProductSum ExactIntercept { get; }

    // Whether to work out a sum again without rounding. As in ScaledLinearSolution, this is so when cancellation costs about
    // half the significand. The magnitude is the sum of the sizes of the terms.
    internal static bool NeedsExactSum(double sum, double magnitude) =>
        !double.IsFinite(sum) || (magnitude > 0 && Math.Abs(sum) <= magnitude * (1.0 / (1 << 26)));

    internal double Evaluate(ReadOnlySpan<double> values)
    {
        var sum = CenteredSums.Compute(values, _centers, _slopes, out var magnitude);

        // The exact sum starts from the original values because subtracting the centers can itself have lost the decisive
        // digits.
        sum = sum + CenterRemainder + CenterValue;
        magnitude += Math.Abs(CenterRemainder) + Math.Abs(CenterValue);
        return NeedsExactSum(sum, magnitude) ? EvaluateExactly(values) : sum;
    }

    // Rounds once, at the end. This is far slower than an ordinary sum.
    private double EvaluateExactly(ReadOnlySpan<double> values)
    {
        var sum = ExactIntercept;
        sum.Add(ExactDotProduct.Compute(values, _slopes));
        return sum.GetSum();
    }
}
