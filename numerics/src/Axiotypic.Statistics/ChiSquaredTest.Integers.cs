// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class ChiSquaredTest
{
    private static ChiSquaredTestResult LongGoodnessOfFit<T>(ReadOnlySpan<T> observed) where T : struct, INumber<T>
    {
        // As for int, the statistic is (n Σx² − (Σx)²) / Σx. This time the two products can
        // take 190 bits, even when their difference is one or two.
        UInt128 total = 0;
        var squares = default(CountProduct);
        foreach (var item in observed)
        {
            ValidateCount(item);
            var count = ulong.CreateChecked(item);
            total += count;
            squares = squares.Add((UInt128)count * count);
        }

        var n = (uint)observed.Length;
        var numerator = squares.Multiply(n).DistanceFrom(CountProduct.Multiply(total, total));
        var mean = new CountProduct(0, total).Divide(n);
        return CreateResult(numerator.Divide(total), observed.Length - 1, mean);
    }

    private static ChiSquaredTestResult IntegerIndependence<T>(CountTable<T> observed, int degrees, bool isCorrected)
        where T : struct, INumber<T>
    {
        // Even two 31-bit dimensions and a 64-bit count leave room in a UInt128 for the total.
        Span<UInt128> rows = observed.RowCount <= 64
            ? stackalloc UInt128[observed.RowCount] : new UInt128[observed.RowCount];
        Span<UInt128> columns = observed.ColumnCount <= 64
            ? stackalloc UInt128[observed.ColumnCount] : new UInt128[observed.ColumnCount];
        columns.Clear();
        UInt128 total = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            UInt128 row = 0;
            for (var j = 0; j < columns.Length; j++)
            {
                var item = observed[i, j];
                ValidateCount(item);
                var count = ulong.CreateChecked(item);
                row += count;
                columns[j] += count;
            }

            rows[i] = row;
            total += row;
        }

        var smallest = CountProduct.Multiply(rows.Min(), columns.Min());
        if (smallest.IsZero)
        {
            return CreateResult(double.NaN, degrees, 0.0);
        }

        var scale = CountProduct.Normalize(total, out var totalPower);
        var statistic = 0.0;
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                var product = CountProduct.Multiply(rows[i], columns[j]);
                var actual = CountProduct.Multiply(ulong.CreateChecked(observed[i, j]), total);
                var distance = actual.DistanceFrom(product);
                if (isCorrected)
                {
                    distance = distance.Correct(total);
                }

                if (distance.IsZero)
                {
                    continue;
                }

                // As in ExactIndependence, round each squared distance divided by product × total once.
                var d = distance.Normalize(out var distancePower);
                var p = product.Normalize(out var productPower);
                var numerator = UInt128.BigMul(d, d, out _);
                var denominator = UInt128.BigMul(p, scale, out _);
                var power = (2 * distancePower) - productPower - totalPower;
                if (!TryDivide(numerator, denominator, power, out var contribution))
                {
                    contribution = ExactContribution(distance, product, total);
                }

                statistic += isCorrected ? contribution * 0.25 : contribution;
            }
        }

        return CreateResult(statistic, degrees, smallest.Divide(total));
    }

    private static double ExactContribution(CountProduct distance, CountProduct product, UInt128 total)
    {
        var exact = distance.ToBigInteger();
        return ExactUnits.Divide(exact * exact, product.ToBigInteger() * total);
    }

    // Normalization drops less than one unit from each 128-bit factor. Multiplying two factors
    // and keeping the high half therefore loses less than three units, including truncation.
    private static bool TryDivide(UInt128 numerator, UInt128 denominator, int exponent, out double result)
    {
        // The exact scaled fraction lies strictly between numerator / divisor and
        // (numerator + 3) / (divisor - 2). Keep at least 55 bits so every double midpoint is even.
        const int Shift = 57;
        var divisor = (denominator >> Shift) + 2;
        var (quotient, remainder) = UInt128.DivRem(numerator, divisor);
        var q = (long)quotient;

        // The interval is narrower than one unit (divisor >= 2^69 and q <= 2^59). Only q + 1
        // can be a midpoint. An odd low bit rounds like any value strictly between q and q + 1.
        double rounded = q | 1;
        if (remainder + (2 * (quotient + 1)) + 3 >= divisor && rounded != ((q + 1) | 1))
        {
            result = default;
            return false;
        }

        result = Math.ScaleB(rounded, exponent - Shift);
        return true;
    }

    // A margin or a sum of category counts has at most 95 bits. Hold both products and their
    // difference exactly. Twice the difference for Yates's correction also fits.
    private readonly struct CountProduct(ulong high, UInt128 low)
    {
        private readonly ulong _high = high;
        private readonly UInt128 _low = low;

        public bool IsZero => _high == 0 && _low == 0;

        public static CountProduct Multiply(UInt128 left, UInt128 right)
        {
            var upper = UInt128.BigMul(left, right, out var lower);
            return new CountProduct((ulong)upper, lower);
        }

        public CountProduct Add(UInt128 value)
        {
            var low = unchecked(_low + value);
            return new CountProduct(low < value ? _high + 1 : _high, low);
        }

        public CountProduct Multiply(uint value)
        {
            var product = Multiply(_low, value);
            return new CountProduct((_high * value) + product._high, product._low);
        }

        public double Divide(UInt128 divisor)
        {
            if (IsZero)
            {
                return divisor == 0 ? double.NaN : 0.0;
            }

            var numerator = Normalize(out var power);
            var denominator = Normalize(divisor, out var divisorPower);
            return TryDivide(numerator, denominator, power - divisorPower, out var result)
                ? result
                : ExactUnits.Divide(ToBigInteger(), divisor);
        }

        public CountProduct DistanceFrom(CountProduct other)
        {
            return _high < other._high || (_high == other._high && _low < other._low)
                ? other.Subtract(this)
                : Subtract(other);
        }

        public CountProduct Correct(UInt128 total)
        {
            var twice = new CountProduct((_high << 1) | (ulong)(_low >> 127), _low << 1);
            return twice._high == 0 && twice._low <= total ? default : twice.Subtract(new CountProduct(0, total));
        }

        public UInt128 Normalize(out int exponent)
        {
            if (_high == 0)
            {
                return Normalize(_low, out exponent);
            }

            exponent = 64 - BitOperations.LeadingZeroCount(_high);
            return ((UInt128)_high << (128 - exponent)) | (_low >> exponent);
        }

        public static UInt128 Normalize(UInt128 value, out int exponent)
        {
            exponent = -(int)UInt128.LeadingZeroCount(value);
            return value << -exponent;
        }

        public BigInteger ToBigInteger() => ((BigInteger)_high << 128) + _low;

        private CountProduct Subtract(CountProduct other)
        {
            var borrow = _low < other._low ? 1UL : 0UL;
            return new CountProduct(_high - other._high - borrow, unchecked(_low - other._low));
        }
    }
}
