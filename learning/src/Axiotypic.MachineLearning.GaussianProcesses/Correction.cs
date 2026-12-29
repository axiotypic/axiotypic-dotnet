// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// One step of iterative refinement for A w = b. Given the remainder r = b - A w, it solves A δ = r with the rounded
// factor of the training covariance A. Adding δ to w changes the remainder to r − Aδ, ideally zero.
internal sealed class Correction
{
    // Subnormal pivots can supply as few as five useful bits per step, instead of about 50. Allow enough steps to cross
    // the full range of representable norms.
    internal const int MaxSteps = 256;

    // Stands for the exponent of zero. Two of these add without overflow.
    private const int ZeroPower = int.MinValue / 4;

    private readonly ScaledLinearSolution? _solution;

    // The binary scale of r stays outside the solve, because r shrinks with each step and would underflow.
    private readonly int _shift;

    private Correction(ScaledLinearSolution? solution, int shift, int normPower) =>
        (_solution, _shift, NormPower) = (solution, shift, normPower);

    // Estimate the scale of rᵀA⁻¹r from the computed rᵀδ. For a positive estimate, 2^NormPower
    // is the next larger power of two.
    internal int NormPower { get; }

    // The remainder is zero, so the solution of A w = b is exact.
    internal bool IsZero => _solution is null;

    // Returns component i of δ as Value × 2^Exponent.
    internal (double Value, int Exponent) this[int i]
    {
        get
        {
            var (value, exponent) = _solution!.GetComponent(i);
            return (value, exponent + _shift);
        }
    }

    internal static Correction Solve(CholeskyFactorization factor, ReadOnlySpan<ExactProductSum> remainder)
    {
        var rhs = new double[remainder.Length];
        var exponents = new int[remainder.Length];
        var largest = int.MinValue;
        var smallest = int.MaxValue;
        for (var i = 0; i < rhs.Length; i++)
        {
            (rhs[i], exponents[i]) = remainder[i].GetNormalizedSum();
            if (rhs[i] != 0)
            {
                largest = Math.Max(largest, exponents[i]);
                smallest = Math.Min(smallest, exponents[i]);
            }
        }

        if (largest == int.MinValue)
        {
            return new Correction(null, 0, ZeroPower);
        }

        // Keep small entries normal where possible, without overflowing the largest.
        var shift = Math.Max(largest - 1023, Math.Min(0, smallest + 1022));
        for (var i = 0; i < rhs.Length; i++)
        {
            rhs[i] = Math.ScaleB(rhs[i], exponents[i] - shift);
        }

        var solution = factor.SolveScaled(rhs);
        // Measure rᵀδ and not the entries of δ, which can be large along directions that hardly matter when the
        // training rows are correlated.
        var norm = new ExactProductSum();
        for (var i = 0; i < rhs.Length; i++)
        {
            var (value, exponent) = solution.GetComponent(i);
            norm.AddProduct(rhs[i], value, exponent + 2 * shift);
        }

        return new Correction(solution, shift, norm.Sign == 0 ? ZeroPower : norm.MagnitudeExponent + 1);
    }
}
