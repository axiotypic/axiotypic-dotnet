// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class HilbertSpaceBasisTests
{
    // The largest relative error of one rounded operation. The tolerances below count such errors along each formula.
    // They take 2 for exp and SinPi, which are not correctly rounded, and round the total up.
    private const double Rounding = 1.0 / (1L << 53);

    // Results near zero can lose this much more when they or their factors become subnormal.
    private const double Smallest = 4 * double.Epsilon;

    private static readonly JsonElement s_reference = ReferenceFile.Load("hilbert_basis.json");

    public static TheoryData<string> WeightCases => ReferenceFile.Names(s_reference.GetProperty("weights"));
    public static TheoryData<string> FunctionCases => ReferenceFile.Names(s_reference.GetProperty("functions"));
    public static TheoryData<string> EndCases => ReferenceFile.Names(s_reference.GetProperty("ends"));
    public static TheoryData<string> CovarianceCases => ReferenceFile.Names(s_reference.GetProperty("covariances"));

    // The weight is (2π)^¼ σ √ℓ exp(−E) with E = (ℓω)² / 4. The factors before the exponential contribute 5 errors, the
    // two halves of the exponential 4 and their products 2. E itself has a relative error of 9, which the
    // exponential turns into 9E.
    private static double WeightTolerance(double exponent) => (11 + 9 * exponent) * Rounding;

    [Fact]
    public void SpectralDensityMatchesTheFourierTransformOfTheKernel()
    {
        foreach (var data in s_reference.GetProperty("densities").EnumerateArray())
        {
            var frequency = Number(data, "frequency");
            var scale = Number(data, "lengthScale");
            var expected = Number(data, "density");
            var actual = HilbertSpaceBasis.SpectralDensity(frequency, scale, Number(data, "variance"));

            // The density is the square of a weight, so it has twice the relative error and one more for the product.
            var exponent = Math.Min(scale * frequency * (scale * frequency) / 4, 750);
            AssertClose(expected, actual, (2 * WeightTolerance(exponent) + Rounding) * expected + Smallest);
            Assert.Equal(actual, HilbertSpaceBasis.SpectralDensity(-frequency, scale, Number(data, "variance")));
        }
    }

    [Theory]
    [MemberData(nameof(WeightCases))]
    public void WeightsAndDerivativesMatchTheReference(string name)
    {
        var data = ReferenceFile.Find(s_reference.GetProperty("weights"), name);
        var scale = Number(data, "lengthScale");
        var variance = Number(data, "variance");
        var basis = new HilbertSpaceBasis(0, Number(data, "halfWidth"), data.GetProperty("count").GetInt32());
        var weights = new double[basis.Count];
        var byScale = new double[basis.Count];
        var byVariance = new double[basis.Count];
        basis.Weights(scale, variance, weights, byScale, byVariance);

        var expected = ReferenceFile.Doubles(data.GetProperty("weights"));
        var expectedByScale = ReferenceFile.Doubles(data.GetProperty("lengthScaleDerivatives"));
        var expectedByVariance = ReferenceFile.Doubles(data.GetProperty("varianceDerivatives"));
        var functions = Functions(data);
        for (var k = 0; k < functions.Length; k++)
        {
            var j = functions[k] - 1;
            var t = functions[k] * (Math.PI / 2) * (scale / basis.HalfWidth);
            var tolerance = WeightTolerance(Math.Min(t * t / 4, 750));
            AssertClose(expected[k], weights[j], tolerance * expected[k] + Smallest);

            // One more error comes from the reciprocal in each derivative.
            AssertClose(expectedByVariance[k], byVariance[j], (tolerance + Rounding) * expectedByVariance[k] + Smallest);

            // The factor 1 − t² can cancel. Its error is at most 11 times 1 + t², so scale the tolerance by that.
            var cancellation = (1 + t * t) / Math.Abs(1 - t * t);
            var relative = double.IsFinite(t * t) ? tolerance + (2 + 11 * cancellation) * Rounding : 0;
            AssertClose(expectedByScale[k], byScale[j], relative * Math.Abs(expectedByScale[k]) + Smallest);
        }

        var only = new double[basis.Count];
        basis.Weights(scale, variance, only);
        Assert.Equal(weights, only);
    }

    [Fact]
    public void DerivativesMatchCentralDifferencesOfTheWeights()
    {
        // For a central difference with relative step h, the truncation error is h²/6 times the scaled third derivative,
        // and the rounding error is at most the relative error of a weight over h. For t ≤ 2.2, the third
        // derivative is below 11 weights and the error of a weight below 22 roundings.
        const double h = 1e-5;
        const double tolerance = 11 * h * h / 6 + 22 * Rounding / h;
        const double scale = 0.7;
        const double variance = 1.9;
        var basis = new HilbertSpaceBasis(0, 2, 4);
        var weights = new double[4];
        var byScale = new double[4];
        var byVariance = new double[4];
        basis.Weights(scale, variance, weights, byScale, byVariance);
        var above = new double[4];
        var below = new double[4];

        basis.Weights(scale * (1 + h), variance, above);
        basis.Weights(scale * (1 - h), variance, below);
        AssertDifferences(byScale, scale);
        basis.Weights(scale, variance * (1 + h), above);
        basis.Weights(scale, variance * (1 - h), below);
        AssertDifferences(byVariance, variance);

        void AssertDifferences(double[] derivatives, double parameter)
        {
            for (var j = 0; j < 4; j++)
            {
                AssertClose((above[j] - below[j]) / (2 * h), derivatives[j] * parameter, tolerance * weights[j]);
            }
        }
    }

    [Theory]
    [MemberData(nameof(FunctionCases))]
    public void FunctionsMatchTheReference(string name)
    {
        var data = ReferenceFile.Find(s_reference.GetProperty("functions"), name);
        var basis = new HilbertSpaceBasis(Number(data, "center"), Number(data, "halfWidth"), data.GetProperty("count").GetInt32());
        var inputs = ReferenceFile.Doubles(data.GetProperty("inputs"));
        var expected = ReferenceFile.Doubles(data.GetProperty("values"));
        var functions = Functions(data);
        var actual = new double[inputs.Length * basis.Count];
        basis.Evaluate(inputs, new TensorSpan<double>(actual, [inputs.Length, basis.Count]));
        for (var i = 0; i < inputs.Length; i++)
        {
            for (var k = 0; k < functions.Length; k++)
            {
                // The input in half-widths has an absolute error of 3, so half of j times it has 2.5j with
                // the product. The sine multiplies that by π. The sine and the amplitude add 5.
                var tolerance = (8 * functions[k] + 5) * Rounding / Math.Sqrt(basis.HalfWidth);
                AssertClose(expected[i * functions.Length + k], actual[i * basis.Count + functions[k] - 1], tolerance);
            }
        }
    }

    [Theory]
    [MemberData(nameof(EndCases))]
    public void TheFirstInputInsideEachEndKeepsItsSmallValues(string name)
    {
        var data = ReferenceFile.Find(s_reference.GetProperty("ends"), name);
        var basis = new HilbertSpaceBasis(Number(data, "center"), Number(data, "halfWidth"), data.GetProperty("count").GetInt32());
        var expected = ReferenceFile.Doubles(data.GetProperty("values"));
        var actual = new double[expected.Length];
        basis.Evaluate(ReferenceFile.Doubles(data.GetProperty("inputs")), new TensorSpan<double>(actual, [2, basis.Count]));

        // The errors are relative here: 1 in the distance to the end, 2 to scale it, 2 for the sine and 3 for the amplitude.
        Assert.All(expected.Zip(actual), pair => AssertClose(pair.First, pair.Second, 8 * Rounding * Math.Abs(pair.First)));
        Assert.True(actual[0] > 0);
        Assert.True(actual[basis.Count] > 0);
    }

    [Fact]
    public void EvenFunctionsKeepSmallDisplacementsFromTheCenter()
    {
        // For a half-width of one, functions 2 and 4 are -sin(πx) and sin(2πx). At x = 2^-60 the cubic
        // correction is less than one rounding, but both distances to the ends round to one.
        var x = Math.ScaleB(1, -60);
        var values = new double[8];
        new HilbertSpaceBasis(0, 1, 4).Evaluate([-x, x], new TensorSpan<double>(values, [2, 4]));

        for (var i = 0; i < 2; i++)
        {
            var angle = (i == 0 ? -x : x) * Math.PI;
            AssertClose(-angle, values[4 * i + 1], 4 * Rounding * Math.Abs(angle));
            AssertClose(2 * angle, values[4 * i + 3], 8 * Rounding * Math.Abs(angle));
        }
    }

    [Fact]
    public void FunctionsAreReflectedInTheCenter()
    {
        var basis = new HilbertSpaceBasis(0, 1, 8);
        double[] inputs = [Math.BitDecrement(1.0), 0.9, 0.3, 1e-9, double.Epsilon];
        var right = new double[inputs.Length * 8];
        var left = new double[inputs.Length * 8];
        basis.Evaluate(inputs, new TensorSpan<double>(right, [inputs.Length, 8]));
        basis.Evaluate([.. inputs.Select(x => -x)], new TensorSpan<double>(left, [inputs.Length, 8]));
        for (var i = 0; i < right.Length; i++)
        {
            // The first, third and later odd-numbered functions are symmetric. The others change sign.
            Assert.Equal(i % 2 == 0 ? left[i] : -left[i], right[i]);
        }
    }

    [Theory]
    [MemberData(nameof(CovarianceCases))]
    public void TheImpliedCovarianceMatchesTheExactKernelWithinTheStatedError(string name)
    {
        var data = ReferenceFile.Find(s_reference.GetProperty("covariances"), name);
        var inputs = ReferenceFile.Doubles(data.GetProperty("inputs"));
        var variance = Number(data, "variance");
        var basis = new HilbertSpaceBasis(Number(data, "center"), Number(data, "halfWidth"), data.GetProperty("count").GetInt32());
        var error = LargestError(basis, inputs, Number(data, "lengthScale"), variance);
        var rounding = CovarianceRounding(basis.Count, variance);

        Assert.InRange(error, 0, Bound(basis, inputs, Number(data, "lengthScale"), variance) + rounding);
        if (data.GetProperty("relativeLimit") is { ValueKind: JsonValueKind.Number } limit)
        {
            Assert.InRange(error, 0, limit.GetDouble() * variance);
        }

        // The bound alone would accept a basis that is too good, or a different approximation. The error of this
        // method is known to many digits.
        AssertClose(Number(data, "error"), error, rounding);
    }

    [Fact]
    public void TheErrorFallsAsFunctionsAreAdded()
    {
        // Each function adds a positive semidefinite term, so the largest remainder is on the diagonal and
        // can only fall. Here the ends of the interval contribute less than 1e-13 of the variance.
        double[] inputs = [-1, -0.7, -0.35, 0, 0.35, 0.7, 1];
        var rounding = CovarianceRounding(36, 1);
        var errors = new double[36];
        for (var count = 1; count <= 36; count++)
        {
            var basis = new HilbertSpaceBasis(0, 1.8, count);
            errors[count - 1] = LargestError(basis, inputs, 0.2, 1);
            Assert.InRange(errors[count - 1], 0, Bound(basis, inputs, 0.2, 1) + rounding);
            if (count > 1)
            {
                Assert.InRange(errors[count - 1], 0, errors[count - 2] + 1e-13 + rounding);
            }
        }

        // The bound at 18 and 36 functions is 0.0034 and 7e-10. One function cannot represent a curve with nine
        // length scales on each side of the center, and leaves most of the variance out.
        Assert.True(errors[0] > 0.5);
        Assert.True(errors[17] < 0.004);
        Assert.True(errors[35] < 1e-9);
    }

    [Fact]
    public void AShortLengthScaleOrANarrowIntervalLosesVariance()
    {
        // The functions have unit norm, so the average variance over the interval is the sum of the squared weights
        // over its length. That sum is a lower Riemann sum of the falling density, which gives erf(π / √32) = 0.568.
        const double scale = 0.05;
        var few = new HilbertSpaceBasis(0, 1.2, 12);
        var weights = new double[12];
        few.Weights(scale, 1, weights);
        var average = TensorPrimitives.Dot<double>(weights, weights) / 2.4;
        Assert.InRange(average, 0, 0.57);

        // Every function is zero at the ends, whatever the count, so the whole variance is missing there.
        var narrow = new HilbertSpaceBasis(0, 1, 200);
        Assert.Equal(3, LargestError(narrow, [-1, 1], 0.5, 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnyLayoutWithDistinctElementsReceivesTheSameValues(bool transposed)
    {
        var basis = new HilbertSpaceBasis(1, 2, 4);
        double[] inputs = [-0.5, 1.25, 2.9];
        var expected = new double[12];
        basis.Evaluate(inputs, new TensorSpan<double>(expected, [3, 4]));

        nint[] strides = transposed ? [2, 7] : [9, 2];
        var storage = new double[40];
        Array.Fill(storage, 7);
        basis.Evaluate(inputs, new TensorSpan<double>(storage, [3, 4], strides));
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                ref var element = ref storage[i * strides[0] + j * strides[1]];
                Assert.Equal(expected[i * 4 + j], element);
                element = 7;
            }
        }

        Assert.All(storage, value => Assert.Equal(7, value));
    }

    [Fact]
    public void ADestinationMayShareStorageButNotElementsWithTheInputs()
    {
        var basis = new HilbertSpaceBasis(0, 2, 2);
        double[] inputs = [-1, 0.5, 1.5];
        var expected = new double[6];
        basis.Evaluate(inputs, new TensorSpan<double>(expected, [3, 2]));

        // Columns 0 and 1 of the basis fill the first and last three elements, around the inputs.
        double[] storage = [7, 7, 7, .. inputs, 7, 7, 7];
        basis.Evaluate(storage.AsSpan(3, 3), new TensorSpan<double>(storage, [3, 2], [1, 6]));
        Assert.Equal<double[]>([expected[0], expected[2], expected[4], .. inputs, expected[1], expected[3], expected[5]], storage);

        double[] shared = [-1, 0.5, 1.5, 7, 7, 7];
        var before = shared.ToArray();
        _ = Assert.ThrowsAny<ArgumentException>(() => basis.Evaluate(shared.AsSpan(0, 3), new TensorSpan<double>(shared, [3, 2])));
        _ = Assert.ThrowsAny<ArgumentException>(() => basis.Evaluate(shared.AsSpan(0, 2), new TensorSpan<double>(shared, 1, [2, 2], [2, 1])));
        Assert.Equal(before, shared);
    }

    [Fact]
    public void NoInputsWriteNothing()
    {
        double[] storage = [7, 7, 7];
        new HilbertSpaceBasis(0, 1, 3).Evaluate([], new TensorSpan<double>(storage, [0, 3]));
        Assert.All(storage, value => Assert.Equal(7, value));
    }

    [Fact]
    public void AnInputOutsideTheIntervalIsRefusedBeforeWriting()
    {
        var basis = new HilbertSpaceBasis(0.1, 0.3, 3);
        var upper = 0.1 + 0.3;
        var lower = 0.1 - 0.3;
        foreach (var bad in (double[])[Math.BitIncrement(upper), Math.BitDecrement(lower), 5, double.NaN,
            double.PositiveInfinity, double.NegativeInfinity])
        {
            double[] destination = [7, 7, 7, 7, 7, 7];
            var error = Assert.Throws<ArgumentOutOfRangeException>("inputs",
                () => basis.Evaluate([0.1, bad], new TensorSpan<double>(destination, [2, 3])));
            Assert.Equal(bad, error.ActualValue);
            Assert.All(destination, value => Assert.Equal(7, value));
        }

        // 0.1 + 0.3 is farther than 0.3 from 0.1 after rounding, but the caller can only mean the end.
        Assert.True(upper - 0.1 > 0.3);
        var ends = new double[6];
        basis.Evaluate([lower, upper], new TensorSpan<double>(ends, [2, 3]));
        Assert.All(ends, value => Assert.Equal(0, value));

        // Far from zero the rounding is larger, and an end would otherwise be one part in ten billion outside.
        var far = new HilbertSpaceBasis(1e6, 0.3, 3);
        far.Evaluate([1e6 - 0.3, 1e6 + 0.3], new TensorSpan<double>(ends, [2, 3]));
        Assert.All(ends, value => Assert.Equal(0, value));
    }

    [Fact]
    public void ADestinationOfTheWrongShapeIsRefused()
    {
        var basis = new HilbertSpaceBasis(0, 1, 3);
        var values = new double[12];
        Array.Fill(values, 7);
        Assert.ThrowsAny<ArgumentException>(() => basis.Evaluate([0, 0.5], new TensorSpan<double>(values, [3, 2])));
        Assert.ThrowsAny<ArgumentException>(() => basis.Evaluate([0, 0.5], new TensorSpan<double>(values, [6])));
        Assert.ThrowsAny<ArgumentException>(() => basis.Evaluate([0, 0.5], new TensorSpan<double>(values, [2, 3], [0, 1])));
        Assert.ThrowsAny<ArgumentException>(() => basis.Evaluate([0, 0.5], new TensorSpan<double>(values, [2, 3], [1, 0])));
        Assert.Throws<ArgumentException>("weights", () => basis.Weights(1, 1, new double[2]));
        Assert.Throws<ArgumentException>("weights", () => basis.Weights(1, 1, new double[4]));
        Assert.Throws<ArgumentException>("weights", () => basis.Weights(1, 1, new double[2], new double[3], new double[3]));
        Assert.Throws<ArgumentException>("lengthScaleDerivatives",
            () => basis.Weights(1, 1, new double[3], new double[4], new double[3]));
        Assert.Throws<ArgumentException>("varianceDerivatives",
            () => basis.Weights(1, 1, new double[3], new double[3], default));
        Assert.Throws<ArgumentException>("lengthScaleDerivatives",
            () => basis.Weights(1, 1, values.AsSpan(0, 3), values.AsSpan(2, 3), values.AsSpan(6, 3)));
        Assert.Throws<ArgumentException>("varianceDerivatives",
            () => basis.Weights(1, 1, values.AsSpan(0, 3), values.AsSpan(3, 3), values.AsSpan(2, 3)));
        Assert.Throws<ArgumentException>("varianceDerivatives",
            () => basis.Weights(1, 1, values.AsSpan(0, 3), values.AsSpan(3, 3), values.AsSpan(5, 3)));
        Assert.All(values, value => Assert.Equal(7, value));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidParametersAreNamed(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>("halfWidth", () => new HilbertSpaceBasis(0, bad, 3));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => HilbertSpaceBasis.SpectralDensity(1, bad, 1));
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => HilbertSpaceBasis.SpectralDensity(1, 1, bad));
        var basis = new HilbertSpaceBasis(0, 1, 1);
        double[] values = [7];
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => basis.Weights(bad, 1, values));
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => basis.Weights(1, bad, values));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => basis.Weights(bad, 1, values, new double[1], new double[1]));
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => basis.Weights(1, bad, values, new double[1], new double[1]));
        Assert.Equal(7, values[0]);
        if (!double.IsFinite(bad))
        {
            Assert.Throws<ArgumentOutOfRangeException>("center", () => new HilbertSpaceBasis(bad, 1, 3));
            Assert.Throws<ArgumentOutOfRangeException>("angularFrequency", () => HilbertSpaceBasis.SpectralDensity(bad, 1, 1));
        }
    }

    [Fact]
    public void AnIntervalThatDoublePrecisionCannotHoldIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>("count", () => new HilbertSpaceBasis(0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => new HilbertSpaceBasis(0, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>("halfWidth", () => new HilbertSpaceBasis(1e20, 1, 3));
        Assert.Throws<ArgumentOutOfRangeException>("halfWidth", () => new HilbertSpaceBasis(1e308, 1e308, 3));
        Assert.Throws<ArgumentOutOfRangeException>("halfWidth", () => new HilbertSpaceBasis(-1e308, 1e308, 3));
    }

    [Fact]
    public void AFiniteIntermediateCanHideDensityOverflow()
    {
        // At zero frequency S = 1.5 × sqrt(2π) × variance. Dividing the overflow midpoint
        // (2^1024 − 2^970) by the multiplier places it between these two adjacent doubles.
        const double TooLarge = 4.781171991226484e307;
        Assert.Throws<OverflowException>(() => HilbertSpaceBasis.SpectralDensity(0, 1.5, TooLarge));
        Assert.Equal(double.MaxValue, HilbertSpaceBasis.SpectralDensity(0, 1.5, Math.BitDecrement(TooLarge)));
    }

    [Fact]
    public void TheFirstStepFromAnEndOrTheCenterCanBeSubnormal()
    {
        // At these distances the cubic term of the sine is too small to affect rounding.
        var values = new double[2];
        var matrix = new TensorSpan<double>(values, [1, 2]);
        new HilbertSpaceBasis(1, 1, 2).Evaluate([double.Epsilon], matrix);
        Assert.Equal(2 * double.Epsilon, values[0]); // π/2 units
        Assert.Equal(3 * double.Epsilon, values[1]); // π units
        new HilbertSpaceBasis(0, 2, 2).Evaluate([double.Epsilon], matrix);
        Assert.Equal(-double.Epsilon, values[1]); // −π/(2√2) units
    }

    [Fact]
    public void HighFrequenciesClearEveryUnusedWeightAndDerivative()
    {
        var basis = new HilbertSpaceBasis(0, 1, 128);
        var weights = Enumerable.Repeat(7.0, basis.Count).ToArray();
        var byScale = weights.ToArray();
        var byVariance = weights.ToArray();
        var only = weights.ToArray();
        basis.Weights(1, 1, weights, byScale, byVariance);
        basis.Weights(1, 1, only);
        Assert.Equal(weights, only);
        Assert.True(weights[0] > 0);
        // For j ≥ 64, the factor exp(−(jπ/2)²/4) is below exp(−2500).
        Assert.All(weights[63..], value => Assert.Equal(0, value));
        Assert.All(byScale[63..], value => Assert.Equal(0, value));
        Assert.All(byVariance[63..], value => Assert.Equal(0, value));
    }

    [Fact]
    public void AResultOutsideTheDoubleRangeIsReported()
    {
        Assert.Throws<OverflowException>(() => HilbertSpaceBasis.SpectralDensity(0, 1e200, 1e200));

        // The largest variance whose density rounds to a double, and the next one.
        const double largest = 1.434351597367945e308;
        Assert.Equal(double.MaxValue, HilbertSpaceBasis.SpectralDensity(0, 0.5, largest));
        Assert.Throws<OverflowException>(() => HilbertSpaceBasis.SpectralDensity(0, 0.5, Math.BitIncrement(largest)));
        var single = new double[1];
        var narrow = new HilbertSpaceBasis(0, 1e-300, 1);
        Assert.Throws<OverflowException>(() => narrow.Weights(1e-310, 1e308, single, new double[1], new double[1]));
        var wide = new HilbertSpaceBasis(0, 1.7e308, 1);
        Assert.Throws<OverflowException>(() => wide.Weights(1e306, 1e-320, single, new double[1], new double[1]));
    }

    // The bound in the documentation. The second term sums the images of an input reflected in the ends of the interval.
    private static double Bound(HilbertSpaceBasis basis, double[] inputs, double scale, double variance)
    {
        var reach = inputs.Max(x => Math.Abs(x - basis.Center));
        var width = basis.HalfWidth;
        var images = 0.0;
        for (var n = 0; n < 50; n++)
        {
            var distance = (width - reach + 2 * n * width) / scale;
            images += Math.Exp(-2 * distance * distance);
        }

        // erfc(t / √2) is twice the upper tail of the standard normal distribution.
        var t = basis.Count * Math.PI * scale / (2 * width);
        return 2 * variance * (2 * NormalDistribution.Standard.UpperProbability(t) + images);
    }

    // A squared weight has a relative error of 22 + 18E and two function values 16j + 10 of their amplitude. Adding the
    // terms contributes at most the count. 18E exp(−2E) is below 4, and the terms sum to at most twice the variance. The exact
    // kernel adds 10. The total is below 2 × variance × (60 + 17 × count) roundings.
    internal static double CovarianceRounding(int count, double variance) => 2 * variance * (60 + 17 * count) * Rounding;

    internal static double LargestError(HilbertSpaceBasis basis, double[] inputs, double scale, double variance)
    {
        var n = inputs.Length;
        var functions = new double[n * basis.Count];
        basis.Evaluate(inputs, new TensorSpan<double>(functions, [n, basis.Count]));
        var weights = new double[basis.Count];
        basis.Weights(scale, variance, weights);
        for (var i = 0; i < n; i++)
        {
            var row = functions.AsSpan(i * basis.Count, basis.Count);
            TensorPrimitives.Multiply(row, weights, row);
        }

        var exact = new StationaryCovariance(scale, variance);
        var largest = 0.0;
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k <= i; k++)
            {
                var implied = TensorPrimitives.Dot<double>(
                    functions.AsSpan(i * basis.Count, basis.Count), functions.AsSpan(k * basis.Count, basis.Count));
                largest = Math.Max(largest, Math.Abs(implied - exact.Evaluate(inputs[i], inputs[k])));
            }
        }

        return largest;
    }

    private static double Number(JsonElement data, string name) => data.GetProperty(name).GetDouble();

    private static int[] Functions(JsonElement data) =>
        [.. data.GetProperty("functions").EnumerateArray().Select(j => j.GetInt32())];

    private static void AssertClose(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(actual - expected) <= tolerance, $"Expected {expected:R} ± {tolerance:G3}, but found {actual:R}.");
}
