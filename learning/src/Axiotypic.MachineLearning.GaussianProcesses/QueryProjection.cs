// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// What the training rows leave undetermined about one query, held without rounding. It replaces the rounded projection
// where double precision loses a posterior covariance to cancellation.
//
// For a query x let b be its covariances with the training rows and w an approximate solution of A w = b, which leaves
// the remainder r = b - A w. The inner product of two queries x and z is their posterior covariance plus rₓᵀA⁻¹r_z.
// That error is at most √(Eₓ E_z) for E = rᵀA⁻¹r. Each correction of w reduces E. The queries of a joint prediction can
// therefore share their projections and correct each one only as often as some pair needs.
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

    // Returns the posterior covariance of two queries plus the noise of a new observation, rounded once. It corrects
    // the projections until every value that the error allows rounds to the same double.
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
