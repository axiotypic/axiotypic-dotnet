// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Statistics;

public sealed class LinearRegressionTests
{
    [Fact]
    public void IntegerFits_MatchExactSumsAndProducts()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var x = GeneratedSamples.CreateIntegers(seed);
            var y = GeneratedSamples.CreateIntegers(seed + 101);
            var n = Math.Min(x.Length, y.Length);
            var fit = LinearRegression.Fit(x.AsSpan(0, n), y.AsSpan(0, n));

            // Compute the textbook formula with unbounded integers. Subtracting the two terms in xx
            // would lose all the digits for neighboring large predictors in double precision.
            BigInteger sumX = 0, sumY = 0, sumXX = 0, sumYY = 0, sumXY = 0;
            for (var i = 0; i < n; i++)
            {
                sumX += x[i];
                sumY += y[i];
                sumXX += (BigInteger)x[i] * x[i];
                sumYY += (BigInteger)y[i] * y[i];
                sumXY += (BigInteger)x[i] * y[i];
            }

            var xx = (n * sumXX) - (sumX * sumX);
            var yy = (n * sumYY) - (sumY * sumY);
            var xy = (n * sumXY) - (sumX * sumY);
            var slope = new ExactFraction(xy, xx);
            var intercept = new ExactFraction((sumY * xx) - (sumX * xy), n * xx);
            var variance = new ExactFraction((xx * yy) - (xy * xy), n * xx * (n - 2));
            var slopeVariance = variance * new ExactFraction(n, xx);
            var interceptVariance = variance * new ExactFraction(sumXX, xx);
            var scale = ExactFraction.Sqrt(new(yy, xx)).ToDouble();
            var interceptScale = (Math.Abs((double)sumY) + (scale * Math.Abs((double)sumX))) / n;
            Assert.Equal(slope.ToDouble(), fit.Slope, 1e-14 * scale);
            Assert.Equal(intercept.ToDouble(), fit.Intercept, 1e-14 * interceptScale);
            AssertRelative(ExactFraction.Sqrt(variance), fit.ResidualStandardDeviation);
            AssertRelative(ExactFraction.Sqrt(slopeVariance), fit.SlopeStandardError);
            AssertRelative(ExactFraction.Sqrt(interceptVariance), fit.InterceptStandardError);
        }

        static void AssertRelative(ExactFraction expected, double actual)
        {
            var value = expected.ToDouble();
            Assert.Equal(value, actual, 1e-14 * value);
        }
    }

    [Fact]
    public void Fits_OfIntegersBeyondTheRangeOfADouble_MatchExactSumsAndProducts()
    {
        var h = BigInteger.One << 1100;
        var limit = (BigInteger.One << 1024) - (BigInteger.One << 970);

        for (var seed = 0; seed < 100; seed++)
        {
            var x = Array.ConvertAll(GeneratedSamples.CreateIntegers(seed), v => (BigInteger)v);
            var y = Array.ConvertAll(GeneratedSamples.CreateIntegers(seed + 101), v => (BigInteger)v);
            var n = Math.Min(x.Length, y.Length);
            (x, y) = (x[..n], y[..n]);

            Check(Array.ConvertAll(x, v => v + h), y);
            Check(x, Array.ConvertAll(y, v => v - h));
            Check(Array.ConvertAll(x, v => v - h), Array.ConvertAll(y, v => v + h));

            // The larger unit brings the intercept back into the range of a double.
            Check(Array.ConvertAll(x, v => (v << 900) + h), y);

            // Some of these values fit in a double and some do not. Rounding must not reach the intercept.
            Check(Array.ConvertAll(x, v => v + limit), Array.ConvertAll(y, v => v + limit));
        }

        static void Check(BigInteger[] x, BigInteger[] y)
        {
            BigInteger n = x.Length;
            var sumX = x.Aggregate((a, b) => a + b);
            var sumY = y.Aggregate((a, b) => a + b);
            var sumXX = x.Select(v => v * v).Aggregate((a, b) => a + b);
            var xx = (n * sumXX) - (sumX * sumX);
            var yy = (n * y.Select(v => v * v).Aggregate((a, b) => a + b)) - (sumY * sumY);
            var xy = (n * x.Zip(y, (a, b) => a * b).Aggregate((a, b) => a + b)) - (sumX * sumY);
            var variance = new ExactFraction((xx * yy) - (xy * xy), n * xx * (n - 2));
            var fit = LinearRegression.Fit<BigInteger, BigInteger>(x, y);

            AssertRelative(new(xy, xx), fit.Slope);
            AssertRelative(new((sumY * xx) - (sumX * xy), n * xx), fit.Intercept);
            AssertRelative(new ExactFraction(xy, 1) / ExactFraction.Sqrt(new(xx * yy, 1)), fit.Correlation);
            AssertRelative(ExactFraction.Sqrt(variance), fit.ResidualStandardDeviation);
            AssertRelative(ExactFraction.Sqrt(variance * new ExactFraction(n, xx)), fit.SlopeStandardError);
            AssertRelative(ExactFraction.Sqrt(variance * new ExactFraction(sumXX, xx)), fit.InterceptStandardError);
        }

        static void AssertRelative(ExactFraction expected, double actual)
        {
            var value = expected.ToDouble();

            if (double.IsInfinity(value))
            {
                Assert.Equal(value, actual);
                return;
            }

            Assert.Equal(value, actual, 1e-14 * Math.Abs(value));
        }
    }

    [Fact]
    public void Lines_BeyondTheRangeOfADouble_KeepTheirCoefficients()
    {
        var h = BigInteger.One << 1100;
        BigInteger[] x = [h, h + 1, h + 2, h + 4];
        int[] near = [0, 1, 2, 4];

        // The two origins cancel and leave an intercept that fits in a double.
        var fit = LinearRegression.Fit(x, Array.ConvertAll(x, v => (3 * v) - 7));
        Assert.Equal((3.0, -7.0, 1.0), (fit.Slope, fit.Intercept, fit.Correlation));
        Assert.Equal(0.0, fit.ResidualStandardDeviation);

        fit = LinearRegression.Fit(x, near);
        Assert.Equal((1.0, double.NegativeInfinity), (fit.Slope, fit.Intercept));

        // A constant response has no correlation.
        fit = LinearRegression.Fit(x, new[] { 5, 5, 5, 5 });
        Assert.Equal((0.0, 5.0, double.NaN), (fit.Slope, fit.Intercept, fit.Correlation));
        Assert.Equal((0.0, double.NaN), (fit.ResidualStandardDeviation, fit.PValue));

        fit = LinearRegression.Fit(near, new[] { h, h, h, h });
        Assert.Equal((0.0, double.PositiveInfinity, double.NaN), (fit.Slope, fit.Intercept, fit.Correlation));

        // A constant predictor is an error, as it is in range.
        Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(new[] { h, h, h, h }, near));

        // A line fixed at zero cannot be measured from an origin.
        Assert.Equal(double.NaN, LinearRegression.Fit(x, near, includeIntercept: false).Slope);
    }

    [Fact]
    public void ColumnsThatPassTheLargestDouble_KeepTheirIntercept()
    {
        // The first value of each rounds to the largest double, and the last to infinity.
        var start = (BigInteger.One << 1024) - (BigInteger.One << 970) - 1;
        BigInteger[] x = [start, start + 1, start + 2, start + 3];
        BigInteger[] y = [start, start - 1, start, start + 3];
        Assert.Equal((double.MaxValue, double.PositiveInfinity), ((double)x[0], (double)x[^1]));

        var fit = LinearRegression.Fit(x, y);
        Assert.Equal((1.0, -1.0), (fit.Slope, fit.Intercept));
    }

    [Fact]
    public void IntervalOfAnInterceptTooLargeForADouble_LeavesItsInnerEndUndefined()
    {
        // In this unit the intercept is 4.2, just too large for a double. Its interval starts at 1.9, which would fit.
        var unit = BigInteger.One << 1022;
        var fit = LinearRegression.Fit(new[] { 0, 1, 2, 3 }, new[] { 4 * unit, 5 * unit, 4 * unit, 5 * unit });
        Assert.Equal(double.PositiveInfinity, fit.Intercept);
        Assert.Equal((double.NaN, double.PositiveInfinity), fit.GetInterceptConfidenceInterval());
    }

    [Theory]
    [InlineData(0, 1, 2, 4)]
    [InlineData(0, 1, 3, 2)]
    public void Decimals_BeyondTheRangeOfADouble_KeepTheirIntercept(params int[] y)
    {
        // The same fit in a unit of 10^307, which keeps the values in range.
        int[] whole = [1000, 1001, 1002, 1004];
        var x = Array.ConvertAll(whole, v => ParseDecimal<Decimal128>(v, 307));
        var expected = LinearRegression.Fit(whole, y);
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(expected.Slope, fit.Slope * 1e307, 1e-14);
        Assert.Equal(expected.Correlation, fit.Correlation, 1e-14);
        Assert.Equal(expected.ResidualStandardDeviation, fit.ResidualStandardDeviation, 1e-14);
        Assert.Equal(expected.PValue, fit.PValue, 1e-14);
        Assert.Equal(expected.Intercept, fit.Intercept, 1e-11);
        Assert.Equal(expected.InterceptStandardError, fit.InterceptStandardError, 1e-11);

        // As the response they give an intercept that is itself too large for a double.
        expected = LinearRegression.Fit(y, whole);
        fit = LinearRegression.Fit(y, x);
        Assert.Equal(expected.Slope, fit.Slope / 1e307, 1e-14);
        Assert.Equal(expected.InterceptStandardError, fit.InterceptStandardError / 1e307, 1e-14);
        Assert.Equal(double.PositiveInfinity, fit.Intercept);
    }

    [Fact]
    public void DecimalsBesideIntegersBeyondADouble_KeepTheirDigits()
    {
        // A double merges or moves these decimals.
        Check(Decimal128.Parse("100000000000000000000", CultureInfo.InvariantCulture), Decimal128.One, 1.0);
        Check(
            Decimal64.Parse("5000000000000.01", CultureInfo.InvariantCulture),
            Decimal64.Parse("0.01", CultureInfo.InvariantCulture),
            0.01);
        Check(7922816251426433759354395.01m, 0.01m, 0.01);

        static void Check<T>(T origin, T step, double unit)
            where T : struct, INumber<T>
        {
            var h = BigInteger.One << 1100;
            BigInteger[] far = [h, h + 1, h + 2, h + 4];
            T[] near = [origin, origin + step, origin + step + step + step, origin + step + step];

            // The sums of squares about the means are 35/4 and 5, and the sum of products is 9/2.
            var fit = LinearRegression.Fit(far, near);
            var swapped = LinearRegression.Fit(near, far);
            var residual = Math.Sqrt((5.0 - (81.0 / 35.0)) / 2.0);
            Assert.Equal(18.0 / 35.0, fit.Slope / unit, 1e-14);
            Assert.Equal(0.9, swapped.Slope * unit, 1e-14);
            Assert.Equal(residual, fit.ResidualStandardDeviation / unit, 1e-14);
            Assert.Equal(residual / Math.Sqrt(8.75), fit.SlopeStandardError / unit, 1e-14);
            Assert.Equal(4.5 / Math.Sqrt(43.75), fit.Correlation, 1e-14);
            Assert.Equal(4.5 / Math.Sqrt(43.75), swapped.Correlation, 1e-14);
        }
    }

    [Fact]
    public void IntegersOfTheCaller_NeedNoOtherConversion()
    {
        // The exact sums read these, and nothing needs a conversion from double.
        OneWayNumber<BigInteger, BigInteger>[] x = [new(1), new(2), new(3), new(5)];
        var fit = LinearRegression.Fit(x, new[] { 3.0, 5.0, 7.0, 11.0 });
        Assert.Equal((2.0, 1.0, 0.0), (fit.Slope, fit.Intercept, fit.ResidualStandardDeviation));
        fit = LinearRegression.Fit(x.AsSpan(0, 2), [3.0, 5.0]);
        Assert.Equal((2.0, 1.0), (fit.Slope, fit.Intercept));
        fit = LinearRegression.Fit(x, new[] { 2.0, 4.0, 6.0, 10.0 }, includeIntercept: false);
        Assert.Equal((2.0, 0.0), (fit.Slope, fit.ResidualStandardDeviation));

        // The exact sums cannot read these. A line through zero needs no other conversion.
        OneWayNumber<BigInteger, double>[] near = [new(1), new(2), new(3), new(5)];
        fit = LinearRegression.Fit(near, new[] { 2.0, 4.0, 6.0, 10.0 }, includeIntercept: false);
        Assert.Equal(2.0, fit.Slope, 1e-14);

        // Beyond the range of a double, that leaves the intercept undefined.
        var h = BigInteger.One << 1100;
        OneWayNumber<BigInteger, double>[] far = [new(h), new(h + 1), new(h + 2), new(h + 4)];
        fit = LinearRegression.Fit(far, new[] { 0, 1, 3, 2 });
        Assert.Equal(18.0 / 35.0, fit.Slope, 1e-14);
        Assert.Equal(double.NaN, fit.Intercept);
    }

    [Theory]
    [InlineData(0, 1, 2, 4)]
    [InlineData(0, 1, 3, 2)]
    public void FractionsOfTheCaller_BeyondTheRangeOfADouble_LeaveTheInterceptUndefined(params int[] y)
    {
        // The fit cannot know how to read these exactly, only that they are not whole numbers.
        int[] offsets = [0, 1, 2, 4];
        var x = Array.ConvertAll(
            offsets, v => new OneWayNumber<Decimal128, double>(ParseDecimal<Decimal128>(1000 + v, 307)));
        var expected = LinearRegression.Fit(offsets, y);
        var fit = LinearRegression.Fit(x, y);
        Assert.Equal(expected.Slope, fit.Slope * 1e307, 1e-14);
        Assert.Equal(expected.Correlation, fit.Correlation, 1e-14);
        Assert.Equal(expected.PValue, fit.PValue, 1e-14);
        Assert.Equal((double.NaN, double.NaN), (fit.Intercept, fit.InterceptStandardError));

        // The standard error of the intercept does not depend on how far the responses lie from zero.
        expected = LinearRegression.Fit(y, offsets);
        fit = LinearRegression.Fit(y, x);
        Assert.Equal(expected.Slope, fit.Slope / 1e307, 1e-14);
        Assert.Equal(expected.InterceptStandardError, fit.InterceptStandardError / 1e307, 1e-14);
        Assert.Equal(double.NaN, fit.Intercept);
    }

    [Fact]
    public void FractionsOfTheCaller_ThatRoundToOneDouble_AreNotAConstantResponse()
    {
        OneWayNumber<Decimal128, double>[] y =
        [
            new(ParseDecimal<Decimal128>(9007199254740992, 0)),
            new(ParseDecimal<Decimal128>(9007199254740993, 0)),
        ];
        Assert.Equal(double.CreateChecked(y[0]), double.CreateChecked(y[1]));

        // In either direction the points differ by one in each coordinate.
        var fit = LinearRegression.Fit([0, 1], y);
        Assert.Equal(1.0, fit.Correlation);
        Assert.Equal(1.0, fit.Slope);

        var reverse = LinearRegression.Fit(y, [0, 1]);
        Assert.Equal(1.0, reverse.Correlation);
        Assert.Equal(1.0, reverse.Slope);
    }

    [Fact]
    public void PerfectLine_InLargeNativeIntegers_MatchesTheFitInLong()
    {
        Assert.SkipUnless(Environment.Is64BitProcess, "A native integer holds these values only in a 64-bit process.");

        // A double cannot tell these neighbors apart.
        long[] x = [1L << 62, (1L << 62) + 1, (1L << 62) + 2, (1L << 62) + 3];
        double[] y = [1.0, 3.0, 5.0, 7.0];
        var expected = LinearRegression.Fit<long, double>(x, y);
        var swapped = LinearRegression.Fit<double, long>(y, x);
        Assert.Equal(2.0, expected.Slope);
        Assert.Equal(0.5, swapped.Slope);

        Check(value => (nint)value);
        Check(value => (nuint)value);
        Check(value => new NaInt<nint>((nint)value));

        void Check<T>(Func<long, T> convert)
            where T : struct, INumberBase<T>
        {
            T[] values = [.. x.Select(convert)];
            Assert.Equal(expected, LinearRegression.Fit<T, double>(values, y));
            Assert.Equal(swapped, LinearRegression.Fit<double, T>(y, values));
        }
    }

    [Fact]
    public void PerfectLine_OfAnyNumberType_IsFittedExactly()
    {
        Check<sbyte>();
        Check<char>();
        Check<nuint>();
        Check<Int128>();
        Check<BigInteger>();
        Check<DateTime64>();
        Check<NaInt<int>>();

        Check<Half>(0.5);
        Check<BFloat16>(0.5);
        Check<float>(0.5);
        Check<NFloat>(0.5);
        Check<decimal>(0.5);
        Check<Complex>(0.5);
        Check<NaFloat<double>>(0.5);
        Check<Decimal32>(0.5);
        Check<Decimal64>(0.5);
        Check<Decimal128>(0.5);
        Check<NaFloat<Decimal32>>(0.5);
        Check<NaFloat<Decimal64>>(0.5);
        Check<NaFloat<Decimal128>>(0.5);

        static void Check<T>(double fraction = 0.0)
            where T : struct, INumberBase<T>
        {
            double[] y = [3.0, 5.0, 7.0, 9.0];
            foreach (var shift in new[] { 0.0, fraction })
            {
                T[] x = [.. Enumerable.Range(1, 4).Select(i => T.CreateChecked(i + shift))];
                var fit = LinearRegression.Fit<T, double>(x, y);
                Assert.Equal(2.0, fit.Slope);
                Assert.Equal(1.0 - (2.0 * shift), fit.Intercept);
                Assert.Equal(0.0, fit.ResidualStandardDeviation);
                Assert.Equal(0.5, LinearRegression.Fit<double, T>(y, x).Slope);
            }
        }
    }

    [Fact]
    public void PerfectLine_InLargeDecimal128Values_KeepsItsCoefficients()
    {
        // A double cannot tell these neighbors apart.
        Decimal128[] x = [.. Enumerable.Range(0, 4).Select(i => ParseDecimal<Decimal128>(1, 21) + i)];
        int[] y = [0, 1, 2, 3];
        var fit = LinearRegression.Fit<Decimal128, int>(x, y);
        Assert.Equal((1.0, -1e21, 1.0), (fit.Slope, fit.Intercept, fit.Correlation));
        AssertPerfect(fit);
        Assert.Equal(fit, LinearRegression.Fit(Array.ConvertAll(x, v => (NaFloat<Decimal128>)v), y));
    }

    [Fact]
    public void PerfectLine_InDecimalsThatADoubleMerges_IsFittedExactly()
    {
        Check<Decimal128>("-1234567890123456789012345678901230", 0);
        Check<Decimal128>("-1234567890123456789012345678901230", -20);
        Check<Decimal128>("1234567890123456789012345678901230", -300);
        Check<Decimal64>("9999999999999990", 0);
        Check<NaFloat<Decimal64>>("9999999999999990", 0);
        Check<Decimal64>("-9999999999999990", -3);
        Check<Decimal64>("9999999999999990", 200);

        // Four neighbors in the last digit of the type, at start * 10^exponent and up.
        static void Check<T>(string start, int exponent)
            where T : struct, INumberBase<T>
        {
            int[] y = [0, 1, 2, 3];
            var first = BigInteger.Parse(start, CultureInfo.InvariantCulture);
            var x = Array.ConvertAll(y, i => ParseDecimal<T>(first + i, exponent));
            Assert.InRange(x.Select(double.CreateChecked).Distinct().Count(), 1, 3);

            var unit = PowerOfTen(exponent);
            var fit = LinearRegression.Fit(x, y);
            AssertClose(new ExactFraction(1, 1) / unit, fit.Slope);
            AssertClose(new(-first, 1), fit.Intercept);
            AssertPerfect(fit);

            fit = LinearRegression.Fit(y, x);
            AssertClose(unit, fit.Slope);
            AssertClose(new ExactFraction(first, 1) * unit, fit.Intercept);
            AssertPerfect(fit);
        }
    }

    [Fact]
    public void PerfectLine_InDecimalFractions_HasNoResidualError()
    {
        Check<decimal>();
        Check<Decimal32>();
        Check<Decimal64>();
        Check<Decimal128>();
        Check<NaFloat<Decimal32>>();
        Check<NaFloat<Decimal64>>();
        Check<NaFloat<Decimal128>>();

        // A double can hold none of these fractions, so reading them as one bends the line.
        static void Check<T>()
            where T : struct, INumberBase<T>
        {
            int[] y = [-3, 1, 2, 3, 4];
            var x = Array.ConvertAll(y, i => ParseDecimal<T>(i, -1));
            var fit = LinearRegression.Fit(x, y);
            Assert.Equal((10.0, 0.0), (fit.Slope, fit.Intercept));
            AssertPerfect(fit);

            fit = LinearRegression.Fit(y, Array.ConvertAll(y, i => ParseDecimal<T>((3 * i) + 7, -2)));
            Assert.Equal((0.03, 0.07), (fit.Slope, fit.Intercept));
            AssertPerfect(fit);

            fit = LinearRegression.Fit(x, y, includeIntercept: false);
            Assert.Equal(10.0, fit.Slope);
            AssertPerfect(fit);
        }
    }

    [Fact]
    public void LargeDecimal32Values_KeepTheirIntercept()
    {
        // Seven digits cannot hold half of a predictor, or the double nearest to it.
        int[] x = [1_234_567, 1_234_569, 1_234_572, 1_234_573, 1_234_578];
        int[] y = [7_654_321, 7_654_329, 7_654_327, 7_654_335, 7_654_341];
        Check<Decimal32>();
        Check<NaFloat<Decimal32>>();

        void Check<T>()
            where T : struct, INumberBase<T>
        {
            var fit = LinearRegression.Fit(
                Array.ConvertAll(x, v => ParseDecimal<T>(v, 90)), Array.ConvertAll(y, v => ParseDecimal<T>(v, 90)));
            Assert.Equal(299.0 / 177.0, fit.Slope, 1e-14);
            Assert.Equal(1.0, fit.Intercept / 1e90 / (985_679_548.0 / 177.0), 1e-14);
        }
    }

    [Fact]
    public void LargeDecimal64Values_KeepTheirIntercept()
    {
        // The slope is one, so the intercept is the difference between the means. It is small, and rounding either origin
        // to a double changes it by hundreds.
        BigInteger start = 9_134_567_890_123_450;
        int[] x = [0, 1, 2, 3, 4];
        int[] y = [13, 11, 15, 13, 17];
        Check<Decimal64>();
        Check<NaFloat<Decimal64>>();

        void Check<T>()
            where T : struct, INumberBase<T>
        {
            var fit = LinearRegression.Fit(
                Array.ConvertAll(x, v => ParseDecimal<T>(start + v, 3)),
                Array.ConvertAll(y, v => ParseDecimal<T>(start + v, 3)));
            Assert.Equal((1.0, 11_800.0), (fit.Slope, fit.Intercept));
        }
    }

    [Fact]
    public void NearlyPerfectDecimalFits_MatchExactSumsAndProducts()
    {
        Check<Decimal64>(16, 280);
        Check<Decimal128>(34, 260);
        Check<NaFloat<Decimal64>>(16, 280);
        Check<NaFloat<Decimal128>>(34, 260);

        static void Check<T>(int digits, int largestExponent)
            where T : struct, INumberBase<T>
        {
            var rng = new Pcg64Dxsm((ulong)digits);
            for (var trial = 0; trial < 100; trial++)
            {
                // The columns are lines in the index, and the last digit of each response then moves a little. A step
                // of 10^8 or more leaves a correlation so near one that the fit needs exact arithmetic.
                var n = rng.NextInt32(3, 12);
                var length = trial % 2 == 0 ? digits : rng.NextInt32(1, digits);
                var startX = NextInteger(rng, length);
                var startY = NextInteger(rng, length);
                BigInteger stepX = rng.NextInt64(1, 1_000_000_000);
                BigInteger stepY = rng.NextInt64(100_000_000, 1_000_000_000) * NextSign(rng);
                var x = new BigInteger[n];
                var y = new BigInteger[n];
                for (var i = 0; i < n; i++)
                {
                    x[i] = startX + (i * stepX);
                    y[i] = startY + (i * stepY) + rng.NextInt32(-1, 2);
                }

                // Whole numbers, fractions, and exponents as large as the results leave room for in a double.
                var exponentX = trial % 3 == 0 ? 0 : rng.NextInt32(-digits, 1);
                var exponentY = trial % 5 == 0
                    ? rng.NextInt32(-largestExponent, largestExponent + 1)
                    : rng.NextInt32(-digits, 1);
                AssertFit<T>(x, exponentX, y, exponentY);
            }
        }

        // The first digit is not a nine, which leaves room to add the steps.
        static BigInteger NextInteger(Pcg64Dxsm rng, int length)
        {
            BigInteger value = rng.NextInt32(1, 9);
            for (var i = 1; i < length; i++)
            {
                value = (10 * value) + rng.NextInt32(10);
            }

            return value * NextSign(rng);
        }

        static int NextSign(Pcg64Dxsm rng)
        {
            return rng.NextInt32(2) == 0 ? 1 : -1;
        }

        static void AssertFit<T>(BigInteger[] x, int exponentX, BigInteger[] y, int exponentY)
            where T : struct, INumberBase<T>
        {
            BigInteger n = x.Length;
            var sumX = Sum(x, x, (a, _) => a);
            var sumY = Sum(y, y, (a, _) => a);
            var sumXX = Sum(x, x, (a, b) => a * b);
            var xx = (n * sumXX) - (sumX * sumX);
            var yy = (n * Sum(y, y, (a, b) => a * b)) - (sumY * sumY);
            var xy = (n * Sum(x, y, (a, b) => a * b)) - (sumX * sumY);
            var variance = new ExactFraction((xx * yy) - (xy * xy), n * xx * (n - 2));
            var unitY = PowerOfTen(exponentY);
            var ratio = unitY / PowerOfTen(exponentX);
            var fit = LinearRegression.Fit(
                Array.ConvertAll(x, v => ParseDecimal<T>(v, exponentX)),
                Array.ConvertAll(y, v => ParseDecimal<T>(v, exponentY)));

            AssertClose(new ExactFraction(xy, xx) * ratio, fit.Slope);
            AssertClose(new ExactFraction((sumY * xx) - (sumX * xy), n * xx) * unitY, fit.Intercept);
            AssertClose(new ExactFraction(xy, 1) / ExactFraction.Sqrt(new(xx * yy, 1)), fit.Correlation);
            AssertClose(ExactFraction.Sqrt(variance) * unitY, fit.ResidualStandardDeviation);
            AssertClose(ExactFraction.Sqrt(variance * new ExactFraction(n, xx)) * ratio, fit.SlopeStandardError);
            AssertClose(
                ExactFraction.Sqrt(variance * new ExactFraction(sumXX, xx)) * unitY, fit.InterceptStandardError);
        }

        static BigInteger Sum(BigInteger[] x, BigInteger[] y, Func<BigInteger, BigInteger, BigInteger> term)
        {
            return x.Zip(y, term).Aggregate((a, b) => a + b);
        }
    }

    [Fact]
    public void Decimals_FarBelowTheRangeOfADouble_AreFittedWithLargerOnes()
    {
        // The unit of the smallest Decimal128 makes whole numbers of more than 6000 digits.
        Decimal128[] x = [Decimal128.Epsilon, 1, 2];
        int[] y = [0, 1, 2];
        var fit = LinearRegression.Fit(x, y);
        Assert.Equal((1.0, 0.0, 1.0), (fit.Slope, fit.Intercept, fit.Correlation));

        fit = LinearRegression.Fit(y, x);
        Assert.Equal((1.0, 0.0, 1.0), (fit.Slope, fit.Intercept, fit.Correlation));
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-322)]
    [InlineData(-330)]
    [InlineData(-390)]
    public void Decimals_BelowTheRangeOfADouble_KeepTheirInterceptBesideATypeThatIsNotExact(int exponent)
    {
        int[] x = [1003, 1001, 1008, 1006];
        int[] y = [6, 9, 7, 12];
        var expected = LinearRegression.Fit(x, y);

        Check(Array.ConvertAll(y, v => (NFloat)v));
        Check(Array.ConvertAll(y, v => new OneWayNumber<double, double>(v)));

        void Check<T>(T[] response)
            where T : struct, INumberBase<T>
        {
            var fit = LinearRegression.Fit(Array.ConvertAll(x, v => ParseDecimal<Decimal64>(v, exponent)), response);
            Assert.Equal(expected.Intercept, fit.Intercept, 1e-12);
            Assert.Equal(expected.InterceptStandardError, fit.InterceptStandardError, 1e-10);
            Assert.Equal(expected.Statistic, fit.Statistic, 1e-14);
        }
    }

    [Theory]
    [InlineData(53)]
    [InlineData(300)]
    public void AResponseLostWhenCenteringCanDetermineTheSlope(int exponent)
    {
        // The predictor sums to zero. Its dot product with the response is 1.
        var large = Math.ScaleB(1.0, exponent);
        double[] x = [large, -large, 0];
        double[] y = [1 / large, 0, 4];
        var fit = LinearRegression.Fit(x, y);
        Assert.Equal(0.5, fit.Slope * large * large, 1e-15);
    }

    [Fact]
    public void AWeakAssociationCanStillGiveANonzeroSlope()
    {
        // The two large responses cancel. Centered x is [-1, -1, 2], so its product with y is 2
        // and its sum of squares is 6. The line passes through the means (2, 1/3).
        double[] x = [1, 1, 4];
        double[] y = [1e100, -1e100, 1];
        var fit = LinearRegression.Fit(x, y);
        Assert.Equal(1.0 / 3, fit.Slope, 1e-15);
        Assert.Equal(-1.0 / 3, fit.Intercept, 1e-15);
    }

    [Fact]
    public void FitThroughTheOrigin_KeepsAProductThatUnderflows()
    {
        // Only the second row has two nonzero values, so it alone gives the slope.
        double[] x = [1.0, 1e-200, 0.0];
        double[] y = [0.0, 1e-200 * Math.ScaleB(1.0, 1000), Math.ScaleB(1.0, 1000)];
        Assert.Equal(x[1] * y[1], LinearRegression.Fit<double, double>(x, y, includeIntercept: false).Slope);

        x = [1.5 * Math.ScaleB(1.0, -1000), 0.0];
        y = [1e-320, 1.0];
        Assert.Equal(y[0] / x[0], LinearRegression.Fit<double, double>(x, y, includeIntercept: false).Slope);
    }

    [Fact]
    public void PerfectIntegerLines_KeepTheirExactCoefficients()
    {
        for (var seed = 1; seed <= 100; seed++)
        {
            var x = GeneratedSamples.CreateChoices(seed, 3 + (seed % 17), 1000);
            var y = Array.ConvertAll(x, v => (seed * v) - 17);
            var fit = LinearRegression.Fit(x, y);

            Assert.Equal(seed, fit.Slope);
            Assert.Equal(-17.0, fit.Intercept);
            Assert.Equal(1.0, fit.RSquared);
            Assert.Equal(0.0, fit.ResidualStandardDeviation);
            Assert.Equal(0.0, fit.PValue);
        }
    }

    [Theory]
    [InlineData(3, 7)]
    [InlineData(-2, 1)]
    [InlineData(1, -5)]
    public void PerfectLine_HasNoResidualError(int slope, int intercept)
    {
        int[] x = [-3, 0, 1, 2, 6, 7, 10];
        var y = Array.ConvertAll(x, v => (double)((v * slope) + intercept));
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(slope, fit.Slope);
        Assert.Equal(intercept, fit.Intercept);
        Assert.Equal(Math.Sign(slope), fit.Correlation);
        Assert.Equal(1.0, fit.RSquared);
        Assert.Equal(0.0, fit.ResidualStandardDeviation);
        Assert.Equal(0.0, fit.SlopeStandardError);
        Assert.Equal(0.0, fit.InterceptStandardError);
        Assert.Equal((fit.Slope, fit.Slope), fit.GetSlopeConfidenceInterval());
        Assert.Equal((fit.Intercept, fit.Intercept), fit.GetInterceptConfidenceInterval());
        Assert.Equal(Math.CopySign(double.PositiveInfinity, slope), fit.Statistic);
        Assert.Equal(0.0, fit.PValue);
        Assert.Equal(1.0, LinearRegression.Fit(x, y,
            slope > 0 ? AlternativeHypothesis.Less : AlternativeHypothesis.Greater).PValue);
    }

    [Fact]
    public void TwoPoints_FitALineWithoutInference()
    {
        double[] x = [1, 5];
        int[] y = [-1, 7];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Equal(2.0, fit.Slope);
        Assert.Equal(-3.0, fit.Intercept);
        Assert.Equal(1.0, fit.Predict(2));
        Assert.Equal(1.0, fit.Correlation);
        Assert.True(double.IsNaN(fit.ResidualStandardDeviation));
        Assert.True(double.IsNaN(fit.SlopeStandardError));
        Assert.True(double.IsNaN(fit.InterceptStandardError));
        Assert.True(double.IsNaN(fit.PValue));
        Assert.True(double.IsNaN(fit.Statistic));
        Assert.Equal((double.NaN, double.NaN), fit.GetSlopeConfidenceInterval());
        Assert.Equal((double.NaN, double.NaN), fit.GetInterceptConfidenceInterval());
    }

    [Fact]
    public void TwoPoints_HaveUnitCorrelationInEitherDirection()
    {
        double[] x = [10.126645355544353, 64.24555553321053];
        double[] y = [2.8636812711431094, 24.802914552764463];
        var increasing = LinearRegression.Fit(x, y);
        var decreasing = LinearRegression.Fit(x, new[] { y[1], y[0] });

        Assert.Equal(1.0, increasing.Correlation);
        Assert.Equal(-1.0, decreasing.Correlation);
        Assert.Equal(1.0, increasing.RSquared);
        Assert.Equal(1.0, decreasing.RSquared);
        Assert.True(double.IsNaN(increasing.PValue));
        Assert.True(double.IsNaN(LinearRegression.Fit(x, new[] { 7, 7 }).Correlation));
        Assert.True(double.IsNaN(LinearRegression.Fit(x, new[] { 7, double.NaN }).Correlation));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FractionalSlope_LeavesNoResidualForAnExactLine(bool includeIntercept)
    {
        double[] x = [0, 3, 6];
        double[] y = [0, 1, 2];
        var fit = LinearRegression.Fit(x, y, includeIntercept: includeIntercept);

        Assert.Equal(1.0 / 3, fit.Slope);
        Assert.Equal(0.0, fit.Intercept);
        Assert.Equal(0.0, fit.ResidualStandardDeviation);
        Assert.Equal(0.0, fit.SlopeStandardError);
        Assert.Equal(double.PositiveInfinity, fit.Statistic);
        Assert.Equal(0.0, fit.PValue);
    }

    [Fact]
    public void FractionalSlope_CancelsALargeOriginBeforeRounding()
    {
        const long M = 1_000_000_000_000_000_000;
        long[] x = [M, M + 10, M + 20];
        long[] y = [M / 10, (M / 10) + 1, (M / 10) + 2];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(0.1, fit.Slope);
        Assert.Equal(0.0, fit.Intercept);
        Assert.Equal(0.0, fit.InterceptStandardError);
        Assert.Equal(0.0, fit.SlopeStandardError);
        Assert.Equal(0.0, fit.ResidualStandardDeviation);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void FractionalSlope_JustPastATie_IsTheNearestDouble(int sign)
    {
        // The slope is 9007199254740993 + 1/4096. The first part alone lies halfway between two doubles.
        var rise = sign * (((((Int128)1 << 53) + 1) * 4096) + 1);
        Int128[] x = [0, 4096, 8192];
        Int128[] y = [0, rise, 2 * rise];

        Assert.Equal(sign * 9007199254740994.0, LinearRegression.Fit(x, y).Slope);
    }

    [Fact]
    public void NeighboringIntegers_FarFromZeroKeepTheirResidual()
    {
        const long M = 1L << 60;
        long[] x = [0, M, M + 1];
        long[] y = [0, M, M + 2];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(1.0, fit.Slope);
        Assert.Equal(-0.5 / M, fit.Intercept, 1e-33);
        Assert.Equal(Math.Sqrt(0.5), fit.ResidualStandardDeviation, 1e-15);
        Assert.Equal(Math.Sqrt(0.75) / M, fit.SlopeStandardError, 1e-33);
        Assert.True(double.IsFinite(fit.Statistic));
        Assert.InRange(fit.PValue, 4e-19, 5e-19);
    }

    [Fact]
    public void TinyResponse_BetweenHugeValuesSurvivesScaling()
    {
        double[] x = [-1e200, 0, 1e200];
        double[] y = [-1e200, 1e-200, 1e200];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(1.0, fit.Slope);
        Assert.Equal(1e-200 / 3, fit.Intercept, 1e-215);
        Assert.Equal(Math.Sqrt(2.0 / 3) * 1e-200, fit.ResidualStandardDeviation, 1e-215);
        Assert.Equal(Math.Sqrt(2.0) / 3 * 1e-200, fit.InterceptStandardError, 1e-215);
    }

    [Fact]
    public void TinyResponse_ContributesToTheInterceptEvenWithoutCorrelation()
    {
        int[] x = [-1, 1, -1, 1, 0];
        double[] y = [-1e200, -1e200, 1e200, 1e200, 1e-200];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(0.0, fit.Slope);
        Assert.Equal(2e-201, fit.Intercept, 1e-216);
        Assert.Equal(0.0, fit.Statistic);
        Assert.Equal(1.0, fit.PValue);
    }

    [Fact]
    public void FractionalIntercept_PreservesDecimalAndNullableIntegerInputs()
    {
        const long M = 1L << 60;
        NaInt<long>[] x = [M, M + 1, M + 2];
        decimal[] y = [M + 0.1m, M + 1.1m, M + 2.1m];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(1.0, fit.Slope);
        Assert.Equal(0.1, fit.Intercept);
        Assert.Equal(0.0, fit.ResidualStandardDeviation);
    }

    [Fact]
    public void ConstantResponse_HasZeroSlopeAndUndefinedCorrelation()
    {
        double[] x = [1, 2, 3];
        double[] y = [double.MaxValue, double.MaxValue, double.MaxValue];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(0.0, fit.Slope);
        Assert.Equal(double.MaxValue, fit.Intercept);
        Assert.Equal(0.0, fit.ResidualStandardDeviation);
        Assert.True(double.IsNaN(fit.Correlation));
        Assert.True(double.IsNaN(fit.RSquared));
        Assert.True(double.IsNaN(fit.Statistic));
        Assert.True(double.IsNaN(fit.PValue));
    }

    [Fact]
    public void FixedIntercept_AllowsANonzeroConstantPredictor()
    {
        int[] x = [2, 2, 2];
        int[] y = [2, 4, 6];
        var fit = LinearRegression.Fit(Series.Create(x), Series.Create(y), includeIntercept: false);

        Assert.False(fit.HasIntercept);
        Assert.Equal(2, fit.DegreesOfFreedom);
        Assert.Equal(2.0, fit.Slope);
        Assert.Equal(0.0, fit.Intercept);
        Assert.Equal(2.0, fit.ResidualStandardDeviation);
        Assert.Equal(1 / Math.Sqrt(3), fit.SlopeStandardError, 1e-15);
        Assert.Equal(6.0 / 7.0, fit.RSquared, 1e-15);
    }

    [Fact]
    public void NearlyPerfectLine_HasMeasurableErrorEvenWhenCorrelationRoundsToOne()
    {
        double[] x = [-2, -1, 0, 1, 2];
        var step = Math.ScaleB(1.0, -40);
        double[] y = [-2, -1, step, 1, 2];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(1.0, fit.Correlation);
        Assert.Equal(1.0, fit.Slope);
        Assert.Equal(step / 5, fit.Intercept);
        Assert.Equal(step * Math.Sqrt(4.0 / 15), fit.ResidualStandardDeviation, 1e-27);
        Assert.True(double.IsFinite(fit.Statistic));
        Assert.InRange(fit.PValue, double.Epsilon, 1e-34);
    }

    [Fact]
    public void Residuals_CanBeFarSmallerThanTheResponses()
    {
        double[] x = [-1e200, 0.0, 1e200];
        double[] y = [-1e200, 1.0, 1e200];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(1.0, fit.Slope);
        Assert.Equal(1.0 / 3, fit.Intercept);
        Assert.Equal(Math.Sqrt(2.0 / 3), fit.ResidualStandardDeviation, 1e-15);
        Assert.Equal(1e-200 / Math.Sqrt(3), fit.SlopeStandardError, 1e-215);
        Assert.True(double.IsFinite(fit.Statistic));
    }

    [Fact]
    public void LargeIntegerOrigins_KeepTheirLowDigitsInAScatteredFit()
    {
        // Near these origins, neighboring doubles are 256 apart. The slope is one, so the intercept is their difference.
        const long X = (1L << 60) + 1;
        const long Y = (1L << 60) + 200;
        var fit = LinearRegression.Fit([X, X + 1, X + 2, X + 3], [Y + 1, Y, Y + 1, Y + 4]);
        Assert.Equal(1.0, fit.Slope, 1e-15);
        Assert.Equal(199.0, fit.Intercept, 1e-12);
        Assert.Equal(Math.Sqrt(2.0), fit.ResidualStandardDeviation, 1e-14);
    }

    [Fact]
    public void ScatteredFit_CancelsLargeOriginsBeforeRoundingAFractionalSlope()
    {
        // Centered predictors are -10, 0, 10 and centered responses are 0, -2, 2.
        // The slope is 20/200, so the intercept is (M/10 + 2) - (M + 10)/10.
        const long M = 1_000_000_000_000_000_000;
        long[] x = [M, M + 10, M + 20];
        long[] y = [(M / 10) + 2, M / 10, (M / 10) + 4];
        var fit = LinearRegression.Fit(x, y);

        Assert.Equal(0.1, fit.Slope);
        Assert.Equal(1.0, fit.Intercept);
        Assert.Equal(Math.Sqrt(6.0), fit.ResidualStandardDeviation, 1e-14);
    }

    [Fact]
    public void LargeIntegerOrigins_CancelBeforeRounding()
    {
        const long Start = long.MaxValue - 100;
        long[] x = [Start, Start + 1, Start + 2, Start + 3];
        ulong[] y = [.. x.Select(value => (2UL * (ulong)value) + 9)];
        var fit = LinearRegression.Fit(x, y);
        Assert.Equal(2.0, fit.Slope);
        Assert.Equal(9.0, fit.Intercept);
        Assert.Equal(0.0, fit.SlopeStandardError);
    }

    [Theory]
    [InlineData(1020, 1020)]
    [InlineData(-1074, -1074)]
    [InlineData(-700, 700)]
    [InlineData(700, -700)]
    public void IndependentChangesOfScale_KeepTheInference(int powerX, int powerY)
    {
        double[] x = [-4, -1, 2, 5, 8];
        double[] y = [0, -2, 1, -4, -6];
        var reference = LinearRegression.Fit(x, y);
        var fit = LinearRegression.Fit(
            Array.ConvertAll(x, v => Math.ScaleB(v, powerX)),
            Array.ConvertAll(y, v => Math.ScaleB(v, powerY)));

        Assert.Equal(reference.Correlation, fit.Correlation);
        Assert.Equal(reference.PValue, fit.PValue);
        Assert.Equal(reference.Statistic, fit.Statistic);
        Assert.Equal(Math.ScaleB(reference.Slope, powerY - powerX), fit.Slope);
        Assert.Equal(Math.ScaleB(reference.Intercept, powerY), fit.Intercept);
        Assert.Equal(Math.ScaleB(reference.SlopeStandardError, powerY - powerX), fit.SlopeStandardError);
        Assert.Equal(Math.ScaleB(reference.InterceptStandardError, powerY), fit.InterceptStandardError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NonFiniteValues_PropagateOnEitherSide(bool includeIntercept)
    {
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        int[] sample = [1, 2, 3];
        Check(LinearRegression.Fit(sample, missing, includeIntercept: includeIntercept));
        Check(LinearRegression.Fit(missing, sample, includeIntercept: includeIntercept));
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            double[] invalid = [1, 2, value];
            Check(LinearRegression.Fit(invalid, sample, includeIntercept: includeIntercept));
            Check(LinearRegression.Fit(sample, invalid, includeIntercept: includeIntercept));
        }

        void Check(LinearRegressionResult result)
        {
            Assert.True(double.IsNaN(result.Slope));
            Assert.Equal(includeIntercept ? double.NaN : 0.0, result.Intercept);
            Assert.True(double.IsNaN(result.PValue));
            Assert.True(double.IsNaN(result.Statistic));
            Assert.True(double.IsNaN(result.Correlation));
            Assert.True(double.IsNaN(result.SlopeStandardError));
            Assert.True(double.IsNaN(result.InterceptStandardError));
            Assert.True(double.IsNaN(result.ResidualStandardDeviation));
            Assert.True(double.IsNaN(result.Predict(0)));
        }
    }

    [Fact]
    public void InvalidInputs_AreRejected()
    {
        int[] x = [3, 2, 1];
        int[] equal = [1, 1, 1];
        var series = Series.Create(x);
        Assert.Throws<ArgumentNullException>(() => LinearRegression.Fit(series, (IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>(() => LinearRegression.Fit((IReadOnlySeries<int>)null!, series));
        Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(x, x.AsSpan(0, 2)));
        Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(x.AsSpan(0, 1), x.AsSpan(0, 1)));
        Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(equal, x));
        Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(new int[3], x, includeIntercept: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => LinearRegression.Fit(x, x, (AlternativeHypothesis)7));

        var fit = LinearRegression.Fit(x, x);
        foreach (var level in new[] { 0.0, 1.0, -0.5, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => fit.GetSlopeConfidenceInterval(level));
            Assert.Throws<ArgumentOutOfRangeException>(() => fit.GetInterceptConfidenceInterval(level));
        }
    }

    private static void AssertClose(ExactFraction expected, double actual)
    {
        var value = expected.ToDouble();
        Assert.Equal(value, actual, 1e-15 * Math.Abs(value));
    }

    private static void AssertPerfect(LinearRegressionResult fit)
    {
        Assert.Equal(1.0, fit.Correlation);
        Assert.Equal(0.0, fit.ResidualStandardDeviation);
        Assert.Equal(0.0, fit.SlopeStandardError);
        Assert.Equal(double.PositiveInfinity, fit.Statistic);
        Assert.Equal(0.0, fit.PValue);
    }
}
