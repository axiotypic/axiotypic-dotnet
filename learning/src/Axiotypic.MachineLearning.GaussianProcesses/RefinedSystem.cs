// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// A second factorization of the training covariance A, for a fit that double precision cannot resolve.
// Rounding can perturb a small pivot or eigenvalue substantially before
// factorization, even when all entries remain in the normal range.
// Rebuild B = S⁻¹ A S⁻¹ from the original kernel terms in pivot order.
// Each Sᵢᵢ = 2^eᵢ brings Bᵢᵢ into [1, 4), even for mixed row scales.
// The discarded covariance and permutation of the fit supply the storage. A search over the parameters reuses the matrix,
// so do not keep this object longer than one trial.
internal sealed class RefinedSystem
{
    private readonly TrainingSystem _system;

    // B = L Lᵀ. The leading double of each L entry is in the lower
    // triangle and its rounding remainder in the upper triangle.
    private readonly double[] _factor;
    private readonly double[] _diagonalTails;
    private readonly int[] _exponents;

    // L⁻¹ S⁻¹ y for the responses y.
    private readonly (double High, double Low)[] _z;

    internal RefinedSystem(TrainingSystem system, ReadOnlySpan<double> targets, double[] matrix, int[] exponents,
        CancellationToken cancellationToken)
    {
        _system = system;
        _factor = matrix;
        _exponents = exponents;
        var n = targets.Length;
        var training = system.Rows;
        _diagonalTails = new double[n];
        var logDeterminant = new ExactProductSum();
        var exponentSum = 0;
        for (var i = 0; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var diagonal = system.Kernel.ExactCovariance(training, i, training, i);
            diagonal.AddProduct(system.NoiseVariance, 1);
            var exponent = diagonal.MagnitudeExponent >> 1;
            exponents[i] = exponent;
            exponentSum += exponent;
            diagonal.Multiply(1, -2 * exponent);

            // Rounding even one multiplier can erase bits of the next pivot
            // when the training rows are almost parallel.
            var row = Row(i);
            var tails = Tails(i);
            for (var j = 0; j < i; j++)
            {
                var entry = system.Kernel.ExactCovariance(training, i, training, j);
                entry.Multiply(1, -exponent - exponents[j]);
                SubtractDot(ref entry, row[..j], tails[..j], Row(j), Tails(j));
                var (high, low) = Divide(entry, matrix[j * n + j], _diagonalTails[j]);
                row[j] = high;
                tails[j] = low;
                AddProduct(ref diagonal, -high, -low, high, low);
            }

            var pivot = diagonal.GetSum();
            if (!(pivot > 0))
            {
                throw new InvalidOperationException("The scaled training covariance must be positive definite.");
            }

            logDeterminant.AddProduct(Math.Log(pivot), 1);
            var root = Math.Sqrt(pivot);
            matrix[i * n + i] = root;
            diagonal.AddProduct(-root, root);
            _diagonalTails[i] = diagonal.GetSum(2 * root);
        }

        // Accumulate zᵀz / 2 without first rounding z.
        _z = SolveLower(targets, [], cancellationToken);
        var halfQuadratic = new ExactProductSum();
        foreach (var (leading, remainder) in _z)
        {
            halfQuadratic.AddProduct(leading, leading, -1);
            halfQuadratic.AddProduct(leading, remainder);
            halfQuadratic.AddProduct(remainder, remainder, -1);
        }

        logDeterminant.AddProduct(2 * exponentSum, Math.Log(2));
        HalfQuadratic = halfQuadratic.GetSum();
        LogDeterminant = logDeterminant.GetSum();
    }

    internal double HalfQuadratic { get; }

    internal double LogDeterminant { get; }

    private int Order => _diagonalTails.Length;

    // Solve L z = S⁻¹ y. The slope can use the same factor with different responses at repeated inputs.
    private (double High, double Low)[] SolveLower(ReadOnlySpan<double> targets,
        ReadOnlySpan<(double Value, int Exponent)> remainders, CancellationToken cancellationToken)
    {
        var z = new (double High, double Low)[Order];
        for (var i = 0; i < Order; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = new ExactProductSum();
            response.AddProduct(targets[i], 1, -_exponents[i]);
            if (!remainders.IsEmpty)
            {
                var (value, exponent) = remainders[i];
                response.AddProduct(value, 1, exponent - _exponents[i]);
            }

            var row = Row(i);
            var tails = Tails(i);
            for (var j = 0; j < i; j++)
            {
                AddProduct(ref response, -row[j], -tails[j], z[j].High, z[j].Low);
            }

            z[i] = Divide(response, _factor[i * Order + i], _diagonalTails[i]);
        }

        return z;
    }

    // The derivative that TrainingSystem.LogLengthScaleDerivative gives, at the precision of this factorization. With
    // E = S⁻¹ D S⁻¹ and β = B⁻¹S⁻¹y it is ½(βᵀEβ − tr(B⁻¹E)). The scales keep B⁻¹ in range where A⁻¹ can overflow.
    internal double LogLengthScaleDerivative(DistanceKernel kernel, TrainingSystem.AveragedResponses? averaged,
        CancellationToken cancellationToken)
    {
        var n = Order;
        var z = averaged is null ? _z : SolveLower(averaged.Values, averaged.Remainders, cancellationToken);
        var inverse = InvertFactor(cancellationToken);
        var weights = new (double High, double Low)[n];
        // The largest weight on a response, α = S⁻¹β, is below 2^largestPower.
        var largestPower = int.MinValue;
        for (var j = 0; j < n; j++)
        {
            // β = L⁻ᵀ z.
            var weight = new ExactProductSum();
            var column = inverse.Column(j);
            var tails = inverse.Tails(j);
            for (var i = j; i < n; i++)
            {
                AddProduct(ref weight, column[i - j], tails[i - j], z[i].High, z[i].Low);
            }

            weights[j] = Divide(weight, 1, 0);
            if (weights[j].High != 0)
            {
                largestPower = Math.Max(largestPower, Math.ILogB(weights[j].High) + 1 - _exponents[j]);
            }
        }

        // Large responses can lift the derivative of a distant pair. A bound on α_iα_j times the variance says how far.
        // DerivativePrecision allows for A⁻¹.
        var weightPower = largestPower == int.MinValue
            ? 0 : Math.Max(0, 2 * largestPower + Math.ILogB(kernel.Maximum) + 1);

        var sum = new ExactProductSum();
        for (var i = 1; i < n; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var column = inverse.Column(i);
            var tails = inverse.Tails(i);
            for (var j = 0; j < i; j++)
            {
                var derivative = kernel.ExactLogLengthScaleDerivative(_system.Row(i), _system.Row(j), weightPower);
                if (derivative.Sign == 0)
                {
                    continue;
                }

                // β_iβ_j less entry (i, j) of B⁻¹ = L⁻ᵀ L⁻¹. D is symmetric with a zero diagonal, so a sum over the pairs
                // needs no half.
                var term = new ExactProductSum();
                AddProduct(ref term, weights[i].High, weights[i].Low, weights[j].High, weights[j].Low);
                SubtractDot(ref term, column, tails, inverse.Column(j)[(i - j)..], inverse.Tails(j)[(i - j)..]);
                term.Multiply(derivative);
                term.Multiply(1, -_exponents[i] - _exponents[j]);
                sum.Add(term);
            }
        }

        return sum.GetSum();
    }

    private InverseFactor InvertFactor(CancellationToken cancellationToken)
    {
        var n = Order;
        var inverse = new InverseFactor(n);
        for (var j = 0; j < n; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var column = inverse.Column(j);
            var tails = inverse.Tails(j);
            var one = new ExactProductSum();
            one.AddProduct(1, 1);
            (column[0], tails[0]) = Divide(one, _factor[j * n + j], _diagonalTails[j]);
            for (var i = j + 1; i < n; i++)
            {
                var entry = new ExactProductSum();
                SubtractDot(ref entry, Row(i)[j..], Tails(i)[j..], column, tails);
                (column[i - j], tails[i - j]) = Divide(entry, _factor[i * n + i], _diagonalTails[i]);
            }
        }

        return inverse;
    }

    // The entries of row i of L before the diagonal.
    private Span<double> Row(int i) => _factor.AsSpan(i * Order, i);

    // The remainders of row i fill the part of row n - 1 - i above the diagonal, so that they are contiguous.
    private Span<double> Tails(int i) => _factor.AsSpan((Order - 1 - i) * Order + Order - i, i);

    private static (double High, double Low) Divide(ExactProductSum value, double divisor, double tail)
    {
        var high = value.GetSum(divisor);
        if (!double.IsFinite(high))
        {
            throw new OverflowException("The log marginal likelihood exceeded the range of double precision.");
        }

        value.AddProduct(-high, divisor);
        value.AddProduct(-high, tail);
        return (high, value.GetSum(divisor));
    }

    // Subtracts the dot product of the leading parts of two vectors, over the length of the first.
    private static void SubtractDot(ref ExactProductSum sum, ReadOnlySpan<double> a, ReadOnlySpan<double> aTails,
        ReadOnlySpan<double> b, ReadOnlySpan<double> bTails)
    {
        b = b[..a.Length];
        bTails = bTails[..a.Length];
        Subtract(ref sum, a, b);
        Subtract(ref sum, a, bTails);
        Subtract(ref sum, aTails, b);
        Subtract(ref sum, aTails, bTails);

        static void Subtract(ref ExactProductSum sum, ReadOnlySpan<double> a, ReadOnlySpan<double> b)
        {
            var product = ExactDotProduct.Compute(a, b);
            product.Multiply(-1);
            sum.Add(product);
        }
    }

    private static void AddProduct(ref ExactProductSum sum, double a, double aTail, double b, double bTail)
    {
        sum.AddProduct(a, b);
        sum.AddProduct(a, bTail);
        sum.AddProduct(aTail, b);
        sum.AddProduct(aTail, bTail);
    }

    // The columns of L⁻¹ from the diagonal down, each contiguous. Column j starts on the diagonal of row j. Its remainders
    // start row n − j, below the diagonal, so one more row holds those of the first column.
    private readonly struct InverseFactor(int order)
    {
        private readonly double[] _values = new double[checked((order + 1) * order)];

        internal Span<double> Column(int j) => _values.AsSpan(j * order + j, order - j);

        internal Span<double> Tails(int j) => _values.AsSpan((order - j) * order, order - j);
    }
}
