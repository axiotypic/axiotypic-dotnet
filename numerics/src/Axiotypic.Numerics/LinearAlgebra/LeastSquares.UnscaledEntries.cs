// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

// The design entries that are too small for the scale of their column. The factors do not need them, because they are smaller
// than the rounding of the factorization by hundreds of powers of two. But one of them can still be all that a row says about a
// response that is just as small. So the solver uses them exactly, in the weights and in the rows.
public sealed partial class LeastSquares
{
    // 2⁻⁸⁰, for OutweighsUnscaled.
    private const double Outweighs = 8.271806125530277E-25;

    // The first fit that needs these calculates them, and the others use them again.
    private ExactProductSum[]? _products;

    /// <summary>An entry without the scale of its column. The scaled design has a zero in its place.</summary>
    private readonly record struct UnscaledEntry(int Row, int Column, double Value);

    // Scales an entry, or keeps it aside and returns zero if the scaled one would be subnormal or zero. It could then lose digits,
    // and so could its products.
    private static double ScaleEntry(double value, int exponent, int row, int column, ref List<UnscaledEntry>? unscaled)
    {
        var scaled = Math.ScaleB(value, -exponent);
        if (Math.Abs(scaled) >= DoubleConstants.SmallestNormal || value == 0)
        {
            return scaled;
        }

        (unscaled ??= []).Add(new UnscaledEntry(row, column, value));
        return 0;
    }

    // Whether a weight, or a sum for a row, is so large that the unscaled entries cannot change a digit of it. This is for a
    // response with one scale, which is then at most two in size. The entries are below 2⁻¹⁰²², and the square of the condition
    // number, which can multiply their part, is below about 2¹⁰⁴. So a far lower limit would be enough for exact arithmetic. But a
    // weight that should be almost zero can be 2⁻¹⁰⁶ or so from rounding, and that would hide what the entries do to it.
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

    // Solves for the whole design M, with the unscaled entries in their places. The result has the exact sum of the steps for each
    // weight, which two doubles may not hold. It is null if the steps do not get shorter. The columns then nearly repeat each
    // other, and rounding in the factors matters more than these entries.
    //
    // The normal equations Mᵀ M x = Mᵀ b are exact here, so forming them loses nothing, and a residual that is far smaller than the
    // response still counts in full. The factors R only find each step d, from Rᵀ R d = Mᵀ (b - M x). This multiplies the error by
    // about the rounding error times the condition number. See Björck (1987), Stability analysis of the method of seminormal
    // equations for linear least squares problems, https://doi.org/10.1016/0024-3795(87)90101-7.
    private ExactProductSum[]? SolveUnscaled(ReadOnlySpan<double> response, double[]? small, int exponent)
    {
        // Two doubles hold this many digits of a weight.
        const int Digits = 110;
        // No coefficient, fitted value or residual in the range of a double depends on a smaller step.
        const int Smallest = -2200;
        var p = ColumnCount;
        var rest = MultiplyResponse(response, small, exponent);
        var weights = new ExactProductSum[p];
        var step = new double[p];
        var permutation = _qr.ColumnPermutation;
        for (var previous = new Scaled(double.PositiveInfinity, 0); ;)
        {
            var largest = int.MinValue;
            foreach (var item in rest)
            {
                largest = Math.Max(largest, item.MagnitudeExponent);
            }

            if (largest < Smallest)
            {
                // A sum of zero has the smallest exponent.
                return weights;
            }

            // A response of zeros does not need these.
            var products = _products ??= MultiplyColumns();
            for (var k = 0; k < p; k++)
            {
                step[k] = Round(rest[permutation[k]], -largest);
            }

            _qr.SolveR(step, transpose: true);
            var length = new Scaled(PinnedPrimitives.Norm<double>(step), largest);
            if (!double.IsPositiveInfinity(previous.Value) && !(length.Ratio(previous) <= 0.5))
            {
                return null;
            }

            previous = length;
            _qr.SolveR(step);
            var isComplete = true;
            for (var k = 0; k < p; k++)
            {
                var j = permutation[k];
                if (step[k] == 0)
                {
                    continue;
                }

                weights[j].AddProduct(step[k], 1, largest);
                isComplete &= IsSmall(Math.ILogB(step[k]) + largest, weights[j]);
                for (var i = 0; i < p; i++)
                {
                    var product = products[Math.Max(i, j) * p + Math.Min(i, j)];
                    product.Multiply(-step[k], largest);
                    rest[i].Add(product);
                }
            }

            // The scale of the other columns can hide a part of a step. What is left of each equation shows that.
            for (var j = 0; j < p; j++)
            {
                isComplete &= rest[j].Sign == 0 || IsSmall(rest[j].MagnitudeExponent, weights[j]);
            }

            if (isComplete)
            {
                return weights;
            }
        }

        static bool IsSmall(int magnitude, in ExactProductSum weight) =>
            magnitude < Smallest || (weight.Sign != 0 && magnitude < weight.MagnitudeExponent - Digits);
    }

    // The lower triangle of Mᵀ M.
    private ExactProductSum[] MultiplyColumns()
    {
        var p = ColumnCount;
        var products = new ExactProductSum[checked(p * p)];
        var start = 0;
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * p, p);
            for (var j = 0; j < p; j++)
            {
                for (var k = 0; k <= j; k++)
                {
                    products[j * p + k].AddProduct(row[j], row[k]);
                }
            }

            // The scaled design has zeros for these entries, so the loop above left them out.
            var entries = NextUnscaled(ref start, i);
            for (var e = 0; e < entries.Length; e++)
            {
                var (_, j, value) = entries[e];
                for (var k = 0; k < p; k++)
                {
                    products[Math.Max(j, k) * p + Math.Min(j, k)].AddProduct(value, row[k], -_exponents[j]);
                }

                for (var f = 0; f <= e; f++)
                {
                    var (_, k, other) = entries[f];
                    products[j * p + k].AddProduct(value, other, -_exponents[j] - _exponents[k]);
                }
            }
        }

        return products;
    }

    // Mᵀ b for both parts of the response.
    private ExactProductSum[] MultiplyResponse(ReadOnlySpan<double> response, double[]? small, int exponent)
    {
        var result = new ExactProductSum[ColumnCount];
        var start = 0;
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * ColumnCount, ColumnCount);
            var tiny = small?[i] ?? 0;
            for (var j = 0; j < row.Length; j++)
            {
                result[j].AddProduct(row[j], response[i], exponent);
                result[j].AddProduct(row[j], tiny, -Scaled.SplitExponent);
            }

            foreach (var (_, j, value) in NextUnscaled(ref start, i))
            {
                result[j].AddProduct(value, response[i], exponent - _exponents[j]);
                result[j].AddProduct(value, tiny, -Scaled.SplitExponent - _exponents[j]);
            }
        }

        return result;
    }

    // Rounds exact weights to one set in the units of the response, or to two sets if rest is not null. The result is false if a
    // weight needs the second set but there is none.
    private static bool TryRoundWeights(ExactProductSum[] exact, int exponent, double[] weights, double[]? rest)
    {
        var keepsDigits = true;
        for (var j = 0; j < exact.Length; j++)
        {
            weights[j] = Round(exact[j], -exponent);
            if (rest is null)
            {
                keepsDigits &= exact[j].Sign == 0 || double.IsNormal(weights[j]);
                continue;
            }

            var remainder = exact[j];
            remainder.AddProduct(-weights[j], 1, exponent);
            rest[j] = Round(remainder, Scaled.SplitExponent);
            if (!double.IsFinite(rest[j]))
            {
                // The rounding of such a large weight is far above the small part of the response.
                rest[j] = 0;
            }
        }

        return keepsDigits;
    }

    // The same as RestoreCoefficients, but from exact weights. The two sets may not hold a weight for a column of tiny entries.
    private double[] RestoreCoefficients(ExactProductSum[] exact, double origin, int exponent)
    {
        var coefficients = new double[exact.Length];
        var intercept = new ExactProductSum();
        intercept.AddProduct(origin, 1, exponent);
        for (var j = 0; j < exact.Length; j++)
        {
            coefficients[j] = DenseMatrix.CheckResult(Round(exact[j], -_exponents[j]));
            if (_intercept)
            {
                var shift = exact[j];
                shift.Multiply(j == 0 ? 1 : -_origins[j]);
                intercept.Add(shift);
            }
        }

        if (_intercept)
        {
            coefficients[0] = DenseMatrix.CheckResult(intercept.GetSum());
        }

        return coefficients;
    }

    // Gets the sum times 2^shift, with one rounding.
    private static double Round(ExactProductSum sum, int shift)
    {
        sum.Multiply(1, shift);
        return sum.GetSum();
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
