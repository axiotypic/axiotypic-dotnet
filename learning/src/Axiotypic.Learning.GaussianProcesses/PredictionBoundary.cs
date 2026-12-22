// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

// E and e are the omitted training and query covariances. Even their binary
// exponents can exceed the range of an int. Keep the signed distance to the
// overflow midpoint in the same comparison as these terms.
internal static class PredictionBoundary
{
    internal static double Round(double value, Kernel kernel, in ReadOnlyTensorSpan<double> training, double noise,
        in ReadOnlyTensorSpan<double> queries, int query, ExactProductSum prior = default, int weightPower = 0,
        ReadOnlySpan<double> targets = default)
    {
        if (kernel.TryGetAffineParameters(out _, out _))
        {
            return value;
        }

        var variance = targets.IsEmpty;
        var n = (int)training.Lengths[0];
        var cross = new ExactProductSum[n];
        var queryTails = new List<ExponentialTail>();
        for (var i = 0; i < n; i++)
        {
            cross[i] = kernel.ExactCovariance(training, i, queries, query, weightPower, queryTails);
        }

        // If the retained reduction vanishes at an exact tie, any omitted
        // query term gives a strictly positive reduction by positive definiteness.
        prior.Multiply(-1);
        prior.AddProduct(1, 1, 1024);
        prior.AddProduct(-1, 1, 970);
        if (variance && prior.Sign == 0 && Array.TrueForAll(cross, static term => term.Sign == 0))
        {
            return queryTails.Count == 0 ? value : double.MaxValue;
        }

        var trainingTails = new List<ExponentialTail>();
        var rows = KernelProjection.TrainingSystem(kernel, training, noise, cross, weightPower, default, trainingTails);
        if (queryTails.Count == 0 && trainingTails.Count == 0)
        {
            return value;
        }

        // With M the midpoint, the inward margin is M − prior + cᵀA⁻¹b.
        // For variance c = b. For a mean c = −sign(mean) y and prior = 0.
        // Keep v = d A⁻¹b and u = d A⁻¹c over the common denominator d = det A.
        var d = ExactPositiveDefiniteSolve.Solve(rows, default);
        var v = Array.ConvertAll(rows, static row => row[^1]);
        var u = v;
        if (!variance)
        {
            for (var i = 0; i < n; i++)
            {
                rows[i][^1] = default;
                rows[i][^1].AddProduct(targets[i], -Math.Sign(value));
            }

            ExactPositiveDefiniteSolve.SolveFactored(rows, default);
            u = Array.ConvertAll(rows, static row => row[^1]);
        }

        prior.Multiply(d);
        for (var i = 0; i < n; i++)
        {
            var product = cross[i];
            product.Multiply(u[i]);
            prior.Add(product);
        }

        // Multiply the margin by d². The linear change is
        // d(uᵀe + fᵀv) − uᵀEv, where f = e for variance and zero for a mean.
        // The exact remainder is (df − Eu)ᵀ(A+E)⁻¹(de − Ev).
        var margin = new ExponentialSum();
        prior.Multiply(d);
        margin.Add(prior);
        var right = new TailVector();
        var left = variance ? right : new TailVector();
        foreach (var tail in queryTails)
        {
            var coefficient = d;
            coefficient.Multiply(tail.Variance);
            right.Add(tail.Argument, tail.Row, coefficient);
            coefficient.Multiply(u[tail.Row]);
            coefficient.Multiply(variance ? 2 : 1);
            margin.Add(tail.Argument, coefficient);
        }

        foreach (var tail in trainingTails)
        {
            AddTrainingTerm(tail, tail.Row, tail.Column);
            AddTrainingTerm(tail, tail.Column, tail.Row);
        }

        // A margin that stays undecided counts as overflow.
        var sign = Resolve(margin, rows, d, left, right, trainingTails);
        return Math.CopySign(sign > 0 ? double.MaxValue : double.PositiveInfinity, value);

        void AddTrainingTerm(ExponentialTail tail, int i, int j)
        {
            var coefficient = v[j];
            coefficient.Multiply(-tail.Variance);
            right.Add(tail.Argument, i, coefficient);
            coefficient.Multiply(u[i]);
            margin.Add(tail.Argument, coefficient);
            if (!variance)
            {
                coefficient = u[j];
                coefficient.Multiply(-tail.Variance);
                left.Add(tail.Argument, i, coefficient);
            }
        }
    }

    private static int Resolve(ExponentialSum margin, ExactProductSum[][] rows, in ExactProductSum d,
        TailVector left, TailVector right, List<ExponentialTail> trainingTails)
    {
        if (left.Terms.Count == 0)
        {
            return margin.Sign();
        }

        if (ReferenceEquals(left, right) && margin.Sign() >= 0)
        {
            // A nonzero residual adds a strictly positive quadratic form.
            return 1;
        }

        // Solve one order at a time only while the remaining bilinear form
        // could reverse the result. Reuse the retained factorization for all
        // right-hand sides sharing an exponential argument.
        for (var order = 0; right.Terms.Count != 0; order++)
        {
            // The rank test and diagonal scales bound each inverse entry
            // by 2^1152. Bound each vector's 1-norm by the sum of absolute
            // coefficients times its largest correlation.
            var bound = left.Magnitude;
            bound.Multiply(right.Magnitude);
            bound.Multiply(1, 1152);
            var sign = margin.SignOutside(left.Minimum.Add(right.Minimum), bound);
            if (sign != 0 || order == rows.Length)
            {
                return sign;
            }

            // z = d A⁻¹r gives d(A+E)⁻¹r = z + (A+E)⁻¹(−Ez).
            // The first pass includes the squared training correlations.
            margin.Multiply(d);
            var next = new TailVector();
            foreach (var (argument, entries) in right.Terms)
            {
                foreach (var row in rows)
                {
                    row[^1] = default;
                }

                foreach (var (index, coefficient) in entries)
                {
                    rows[index][^1] = coefficient;
                }

                ExactPositiveDefiniteSolve.SolveFactored(rows, default);
                foreach (var (other, components) in left.Terms)
                {
                    var product = new ExactProductSum();
                    foreach (var (index, coefficient) in components)
                    {
                        var term = rows[index][^1];
                        term.Multiply(coefficient);
                        product.Add(term);
                    }

                    margin.Add(argument.Add(other), product);
                }

                foreach (var tail in trainingTails)
                {
                    var combined = argument.Add(tail.Argument);
                    var term = rows[tail.Row][^1];
                    term.Multiply(-tail.Variance);
                    next.Add(combined, tail.Column, term);
                    term = rows[tail.Column][^1];
                    term.Multiply(-tail.Variance);
                    next.Add(combined, tail.Row, term);
                }
            }

            right = next;
        }

        return margin.Sign();
    }

    // Sparse vector coefficients grouped by the exact rational argument.
    private sealed class TailVector
    {
        internal SortedDictionary<ExponentialArgument, Dictionary<int, ExactProductSum>> Terms { get; } =
            new(Comparer<ExponentialArgument>.Create(static (x, y) => x.Subtract(y).Numerator.Sign));

        internal ExponentialArgument Minimum => Terms.First().Key;
        internal ExactProductSum Magnitude { get; private set; }

        internal void Add(in ExponentialArgument argument, int index, ExactProductSum coefficient)
        {
            if (coefficient.Sign == 0)
            {
                return;
            }

            if (!Terms.TryGetValue(argument, out var entries))
            {
                entries = [];
                Terms.Add(argument, entries);
            }

            var magnitude = Magnitude;
            magnitude.AddMagnitude(coefficient);
            Magnitude = magnitude;
            coefficient.Add(entries.GetValueOrDefault(index));
            if (coefficient.Sign != 0)
            {
                entries[index] = coefficient;
            }
            else
            {
                entries.Remove(index);
                if (entries.Count == 0)
                {
                    Terms.Remove(argument);
                }
            }
        }
    }
}
