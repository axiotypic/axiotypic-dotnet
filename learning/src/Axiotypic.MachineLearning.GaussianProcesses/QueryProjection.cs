// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// When the prior covariance and the reduction from training nearly cancel, their difference can lose
// most of its significant digits. For example, a prior variance of 1 reduced by 0.99999999
// leaves just 0.00000001. An error of 0.000000001 in the reduction changes that answer by 10%.
// Instead, track the prediction error f(x) − wᵀy at higher precision.
//
// Let y be the training responses relative to their prior means and A their covariance. For a query
// x let b be its covariances with y. Approximate weights w leave a remainder r = b − Aw.
// The covariance of two prediction errors is the posterior covariance of the
// function values plus rₓᵀA⁻¹r_z. By the Cauchy-Schwarz inequality the extra term has magnitude at most
// √(Eₓ E_z), where E = rᵀA⁻¹r. A joint prediction can reuse the same projection in many pairs and
// improve its weights whenever a pair needs a smaller error bound.
internal abstract class QueryProjection(TrainingSystem system, CancellationToken cancellationToken)
{
    // No product of a variance and two features is smaller than 2^(3 × -1074), other than zero.
    private const int SmallestPower = 3 * -1074;

    private Correction? _next;
    private int _steps;

    protected TrainingSystem System { get; } = system;

    // Projections belong to a single prediction. The training system is shared by all readers.
    protected CancellationToken Token { get; } = cancellationToken;

    // Solved from the present remainder, but not yet applied.
    private Correction Next => _next ??= Correction.Solve(System.Factor, Remainder());

    // Refine until the error bounds round to the same double or the tie rule below applies.
    // For the variance of a new observation, add its noise variance before rounding.
    internal static double Covariance(QueryProjection first, QueryProjection second, double noise = 0)
    {
        while (true)
        {
            first.Token.ThrowIfCancellationRequested();
            var sum = first.InnerProduct(second);
            sum.AddProduct(noise, 1);
            if (first.Next.IsZero || second.Next.IsZero)
            {
                return sum.GetSum();
            }

            // The error is below 2^power. One bit rounds the mean of the two exponents up. Another allows for the
            // rounded factor that measured the norms. The error of a variance is never negative.
            var power = Math.Max(SmallestPower, ((first.Next.NormPower + second.Next.NormPower + 1) >> 1) + 1);
            var (lower, upper) = (sum, sum);
            lower.AddProduct(-1, 1, power);
            if (first != second)
            {
                upper.AddProduct(1, 1, power);
            }

            var low = lower.GetSum();
            var high = upper.GetSum();
            if (low == high)
            {
                return high;
            }

            // A result halfway between two doubles stays unsettled, because its error only approaches zero. Once the
            // error is too small to come from the data, round such a result to the even double. Do the same if the
            // corrections run out with one rounding step left between the bounds.
            var next = first.Next.NormPower >= second.Next.NormPower ? first : second;
            if (power == SmallestPower || (next._steps == Correction.MaxSteps && Math.BitIncrement(low) == high))
            {
                return (BitConverter.DoubleToInt64Bits(low) & 1) == 0 ? low : high;
            }

            next.Correct();
        }
    }

    private void Correct()
    {
        TrainingSystem.ThrowIfStalled(_steps++);
        Apply(Next);
        _next = null;
    }

    // Both queries belong to the same model, so their projections have the same type.
    protected abstract ExactProductSum InnerProduct(QueryProjection other);

    // Returns r.
    protected abstract ExactProductSum[] Remainder();

    // Adds the correction to w.
    protected abstract void Apply(Correction correction);
}
