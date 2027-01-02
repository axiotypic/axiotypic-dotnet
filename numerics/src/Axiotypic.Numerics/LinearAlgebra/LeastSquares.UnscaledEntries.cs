// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

// The design entries that are too small for the scale of their column. The factors do not need them, because they are smaller
// than the rounding of the factorization by hundreds of powers of two. But one of them can still be all that a row says about a
// response that is just as small. So the solver adds their part to the weights, and the rows use them exactly.
public sealed partial class LeastSquares
{
    // 2⁻⁷⁰⁰, for OutweighsUnscaled.
    private const double Outweighs = 1.90109156629516e-211;

    /// <summary>An entry without the scale of its column. The scaled design has a zero in its place.</summary>
    private readonly record struct UnscaledEntry(int Row, int Column, double Value);

    // Scales an entry, or keeps it aside and returns zero if the scaled one would have fewer digits or none.
    private static double ScaleEntry(double value, int exponent, int row, int column, ref List<UnscaledEntry>? unscaled)
    {
        var scaled = Math.ScaleB(value, -exponent);
        // Scaling up is always exact, even for a subnormal number.
        if (Math.Abs(scaled) >= DoubleConstants.SmallestNormal || exponent <= 0 || value == 0)
        {
            return scaled;
        }

        (unscaled ??= []).Add(new UnscaledEntry(row, column, value));
        return 0;
    }

    // Whether a weight, or a sum for a row, is so large that the unscaled entries cannot change a digit of it. This is for a
    // response with one scale, which is then at most two in size. The entries are below 2⁻¹⁰²². The condition number is below about
    // 2⁵², and its square can multiply their part. That leaves more than 2¹⁰⁰ for the number of rows and columns.
    private static bool OutweighsUnscaled(double value) => Math.Abs(value) >= Outweighs;

    // Gets the entries of one row. They are in the order of the rows, and start is where the last row ended.
    private ReadOnlySpan<UnscaledEntry> NextUnscaled(ref int start, int row)
    {
        var first = start;
        while (start < _unscaled.Length && _unscaled[start].Row == row)
        {
            start++;
        }

        return _unscaled.AsSpan(first, start - first);
    }

    // Finds the second set of weights for the whole design A + E, where E has the unscaled entries and A has zeros in their place.
    // For the response b, the weights x + y and the residuals r = b - (A + E) (x + y), the least-squares condition is
    // (A + E)ᵀ r = 0. The first set x already has Aᵀ (b₁ - A x) = 0 for the large part b₁ of the response. So y is the solution
    // for the small part less E (x + y), plus (Aᵀ A)⁻¹ Eᵀ r. Each pass puts the last y in the right side. That makes the error
    // at least 2⁹⁰⁰ times smaller, because E is below 2⁻¹⁰²² and the square of the condition number is below about 2¹⁰⁴. A double
    // spans fewer than 2²¹⁰⁰, so the fourth pass can change nothing.
    //
    // The first set of weights and the large responses are divided by 2^exponent, and the second set and the small responses by
    // 2^unit.
    private double[] SolveUnscaled(ReadOnlySpan<double> response, double[]? small, double[] weights, double[]? rest,
        int exponent, int unit, Span<double> step)
    {
        const int Passes = 4;
        var permutation = _qr.ColumnPermutation;
        var target = new double[RowCount];
        var gradient = new ExactProductSum[ColumnCount];
        for (var pass = 0; ; pass++)
        {
            small?.CopyTo(target, 0);
            Array.Clear(gradient);
            for (var start = 0; start < _unscaled.Length;)
            {
                var i = _unscaled[start].Row;
                var entries = NextUnscaled(ref start, i);
                var row = _design.AsSpan(i * ColumnCount, ColumnCount);
                var large = new Cancellation();
                large.Add(response[i], 1, exponent);
                for (var j = 0; j < row.Length; j++)
                {
                    large.Add(-row[j], weights[j], exponent);
                }

                var remainder = new Cancellation();
                remainder.Add(small?[i] ?? 0, 1, unit);
                foreach (var (_, j, value) in entries)
                {
                    remainder.Add(-value, weights[j], exponent - _exponents[j]);
                    remainder.Add(-value, rest?[j] ?? 0, unit - _exponents[j]);
                }

                target[i] = remainder.GetSum(-unit);
                for (var j = 0; j < row.Length; j++)
                {
                    remainder.Add(-row[j], rest?[j] ?? 0, unit);
                }

                foreach (var (_, j, value) in entries)
                {
                    large.AddTo(ref gradient[j], value, -_exponents[j] - unit);
                    remainder.AddTo(ref gradient[j], value, -_exponents[j] - unit);
                }
            }

            var next = SolveAndRefine(target, step);
            for (var j = 0; j < ColumnCount; j++)
            {
                step[j] = gradient[permutation[j]].GetSum();
            }

            _qr.SolveR(step, transpose: true);
            _qr.SolveR(step);
            for (var j = 0; j < ColumnCount; j++)
            {
                next[permutation[j]] += step[j];
            }

            if (pass == Passes - 1 || (rest is not null && next.AsSpan().SequenceEqual(rest)))
            {
                return next;
            }

            rest = next;
        }
    }

    // Adds a second set of weights to the first. The result is false if a sum is too small to keep its digits.
    private static bool TryAddWeights(Span<double> weights, int exponent, ReadOnlySpan<double> second, int unit)
    {
        var keepsDigits = true;
        for (var j = 0; j < weights.Length; j++)
        {
            if (second[j] != 0)
            {
                weights[j] = new Scaled(weights[j], exponent).Subtract(new Scaled(-second[j], unit)).Restore(-exponent);
                keepsDigits &= double.IsNormal(weights[j]);
            }
        }

        return keepsDigits;
    }

    // An exact residual and the size of its terms.
    private struct Cancellation
    {
        private ExactProductSum _sum;
        private ExactProductSum _magnitude;

        public void Add(double x, double y, int exponent)
        {
            var term = new ExactProductSum();
            term.AddProduct(x, y, exponent);
            _sum.Add(term);
            _magnitude.AddMagnitude(term);
        }

        // Gets the sum times 2^exponent.
        public readonly double GetSum(int exponent)
        {
            var (value, power) = _sum.GetNormalizedSum();
            return Math.ScaleB(value, power + exponent);
        }

        // Adds the residual × value × 2^exponent to a sum. The weights are rounded, so a residual that is far smaller than its
        // terms is only rounding. It should be zero, and can be far larger than the residuals that matter here.
        public readonly void AddTo(ref ExactProductSum gradient, double value, int exponent)
        {
            const int Digits = 40;
            if (_sum.Sign != 0 && _magnitude.MagnitudeExponent - _sum.MagnitudeExponent < Digits)
            {
                var (residual, power) = _sum.GetNormalizedSum();
                gradient.AddProduct(value, residual, power + exponent);
            }
        }
    }

    // The same as Evaluate for both parts of the response together, for a row with unscaled entries. The terms can differ in size
    // by more than the range of a double, so this adds them exactly.
    private (Scaled Fitted, Scaled Residual, Scaled Model) EvaluateUnscaled(int row, ReadOnlySpan<UnscaledEntry> entries,
        double[] weights, double[]? rest, int exponent, double response, double small, double origin, double mean,
        double smallMean)
    {
        var sum = new ExactProductSum();
        var scaled = _design.AsSpan(row * ColumnCount, ColumnCount);
        for (var j = 0; j < scaled.Length; j++)
        {
            AddTerm(ref sum, scaled[j], 0, j, weights, rest, exponent);
        }

        foreach (var (_, j, value) in entries)
        {
            AddTerm(ref sum, value, -_exponents[j], j, weights, rest, exponent);
        }

        var residual = Combine(sum, -1, response, small);
        return (Combine(sum, 1, origin, 0), residual, Combine(sum, 1, -mean, -smallMean));

        Scaled Combine(ExactProductSum total, double sign, double large, double small)
        {
            total.Multiply(sign);
            total.AddProduct(large, 1, exponent);
            total.AddProduct(small, 1, -Scaled.SplitExponent);
            var (value, power) = total.GetNormalizedSum();
            return new Scaled(value, power);
        }
    }

    // Adds value × 2^shift × (weight of column j), with both sets of weights.
    private static void AddTerm(ref ExactProductSum sum, double value, int shift, int j, double[] weights, double[]? rest,
        int exponent)
    {
        sum.AddProduct(value, weights[j], shift + exponent);
        sum.AddProduct(value, rest?[j] ?? 0, shift - Scaled.SplitExponent);
    }
}
