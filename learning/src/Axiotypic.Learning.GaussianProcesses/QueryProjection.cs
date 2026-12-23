// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning.GaussianProcesses;

// What the training rows leave undetermined about one query, held without rounding. It replaces the rounded projection
// where double precision loses a posterior covariance to cancellation.
//
// For a query x let b be its covariances with the training rows and w an approximate solution of A w = b, which leaves
// the remainder r = b - A w. The inner product of two queries x and z is their posterior covariance plus rₓᵀA⁻¹r_z.
// That error is at most √(Eₓ E_z) for E = rᵀA⁻¹r. Each correction of w reduces E. The queries of a joint prediction can
// therefore share their projections and correct each one only as often as some pair needs.
internal abstract class QueryProjection(TrainingSystem system)
{
    // Bits of the result that the error must not reach. 53 of them are kept, and the rest make it very unlikely that
    // the error changes the rounding.
    private const int Precision = 72;

    private Correction? _next;
    private int _steps;

    protected TrainingSystem System { get; } = system;

    // Solved from the present remainder, but not yet applied.
    private Correction Next => _next ??= Correction.Solve(System.Factor, Remainder());

    // Returns the posterior covariance of two queries plus the noise of a new observation, rounded once.
    internal static double Covariance(QueryProjection first, QueryProjection second, double noise = 0)
    {
        while (true)
        {
            var sum = first.InnerProduct(second);
            sum.AddProduct(noise, 1);

            // Below half of double.Epsilon a result rounds to zero, however small it is.
            var power = Math.Max(-1075, sum.MagnitudeExponent);
            if (first.Next.NormPower + second.Next.NormPower <= 2 * (power - Precision))
            {
                return sum.GetSum();
            }

            // The sum can get smaller as its error goes, so check again after each correction.
            (first.Next.NormPower >= second.Next.NormPower ? first : second).Correct();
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
