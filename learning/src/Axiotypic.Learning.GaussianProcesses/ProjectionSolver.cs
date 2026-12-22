// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning.GaussianProcesses;

// Both feature-space and kernel-space projections remove the component along
// the observed directions by solving A δ = b with the existing training factor.
// Keep the common binary scale outside the solve when b would underflow.
internal sealed class ProjectionSolver(CholeskyFactorization factor)
{
    private readonly double[] _rhs = new double[factor.Order];
    private readonly int[] _exponents = new int[factor.Order];

    internal void Set(int index, in ExactProductSum covariance) =>
        (_rhs[index], _exponents[index]) = covariance.GetNormalizedSum();

    internal ScaledLinearSolution? Solve(int negligiblePower, int pass, out int shift)
    {
        var largest = int.MinValue;
        var smallest = int.MaxValue;
        for (var i = 0; i < _rhs.Length; i++)
        {
            if (_rhs[i] != 0)
            {
                largest = Math.Max(largest, _exponents[i]);
                smallest = Math.Min(smallest, _exponents[i]);
            }
        }

        if (largest == int.MinValue)
        {
            shift = 0;
            return null;
        }

        // Keep small covariances normal where possible, without overflowing the largest.
        shift = Math.Max(largest - 1023, Math.Min(0, smallest + 1022));
        for (var i = 0; i < _rhs.Length; i++)
        {
            _rhs[i] = Math.ScaleB(_rhs[i], _exponents[i] - shift);
        }

        var weights = factor.SolveScaled(_rhs);
        // bᵀA⁻¹b is the squared norm of the correction. Measuring it with
        // the whole factor matters when training directions are correlated.
        var correction = new ExactProductSum();
        for (var i = 0; i < _rhs.Length; i++)
        {
            var (value, exponent) = weights.GetComponent(i);
            correction.AddProduct(_rhs[i], value, exponent + 2 * shift);
        }

        if (correction.MagnitudeExponent <= negligiblePower)
        {
            return null;
        }

        // A well-conditioned pass typically recovers about 50 binary digits.
        // Subnormal pivots can supply as few as five useful bits, so allow
        // enough passes to cross the full range of representable norms.
        if (pass == 256)
        {
            throw new InvalidOperationException("The posterior projection did not converge. Rescale the features.");
        }

        return weights;
    }
}
