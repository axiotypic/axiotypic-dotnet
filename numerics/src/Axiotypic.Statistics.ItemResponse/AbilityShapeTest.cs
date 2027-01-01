// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Tests whether the normal curve of ability would describe the answers better if two numbers bent it.</summary>
/// <remarks>
/// <para>
/// This is a score test. Bend each curve as <see cref="BentNormal"/> does, where the model says that both numbers are 0. The
/// first derivatives of the log likelihood for them then show whether other values would fit better, without fitting them.
/// </para>
/// <para>
/// The values of the items come from the same answers, and they take up most of the evidence about the shape. So the variance of
/// the two derivatives needs the expected products of the derivatives for all the values at once. This draws answers from the
/// fit to find them, with the same items for each person as in the data. The draws are the same each time.
/// </para>
/// </remarks>
internal sealed class AbilityShapeTest
{
    // With this many draws the variance is wrong by about 1%, which moves a p-value of 0.05 by about 0.002.
    private const int FewestDraws = 16_384;
    private const int DrawsPerValue = 32;
    private const int DrawsPerPart = 512;

    // Work on draws with about this many numbers at a time. The sums then do not depend on the number of threads.
    private const long BatchNumbers = 1 << 23;

    // Less than this share of a variance is the rounding of the sums.
    private const double SmallestShare = 1e-6;

    private readonly FittedAnswers _answers;
    private readonly ValueLayout _layout;

    // For each curve, the two functions of ability at each node, less their means under the curve.
    private readonly double[][] _functions;

    // The information about the values of the fit, the products of the two derivatives of each curve with theirs, and the products
    // of those two derivatives with each other.
    private readonly double[] _fitted;
    private readonly double[] _cross;
    private readonly double[] _own;

    private AbilityShapeTest(FittedAnswers answers, bool isShared)
    {
        _answers = answers;
        _layout = new ValueLayout(answers.Data.ItemCount, isShared, answers.Curves.FreeCount);
        _fitted = new double[checked(_layout.Count * _layout.Count)];
        _cross = new double[checked(2 * answers.Curves.Count * _layout.Count)];
        _own = new double[4 * answers.Curves.Count];
        _functions = new double[answers.Curves.Count][];
    }

    /// <summary>Tests each curve.</summary>
    /// <param name="answers">The answers at the values of a fit with normal curves.</param>
    /// <param name="isShared">Whether the items share a slope.</param>
    /// <param name="workers">The most threads.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    internal static Evidence[] Run(FittedAnswers answers, bool isShared, int workers, CancellationToken cancellationToken)
    {
        var test = new AbilityShapeTest(answers, isShared);
        var curves = (NormalCurves)answers.Curves;
        for (var curve = 0; curve < curves.Count; curve++)
        {
            test._functions[curve] = GetFunctions(answers, curves, curve);
        }

        var draws = test.AddDraws(workers, cancellationToken);
        return test.Solve(draws);
    }

    private static double[] GetFunctions(FittedAnswers answers, NormalCurves curves, int curve)
    {
        var abilities = answers.Likelihood.Abilities;
        var shares = new double[abilities.Length];
        curves.WriteLogDensity(curve, abilities, shares);
        PinnedPrimitives.Exp(shares, shares);
        PinnedPrimitives.Divide(shares, PinnedPrimitives.Sum<double>(shares), shares);
        var values = new double[2 * abilities.Length];
        var (firstMean, secondMean) = (0.0, 0.0);
        for (var node = 0; node < abilities.Length; node++)
        {
            var distance = (abilities[node] - curves.Means[curve]) / curves.Deviations[curve];
            (values[2 * node], values[2 * node + 1]) = (Math.Tanh(distance), BentNormal.LogCosh(distance));
            firstMean += shares[node] * values[2 * node];
            secondMean += shares[node] * values[2 * node + 1];
        }

        for (var node = 0; node < abilities.Length; node++)
        {
            values[2 * node] -= firstMean;
            values[2 * node + 1] -= secondMean;
        }

        return values;
    }

    /// <summary>Draws answers for everyone, and adds the products of their derivatives.</summary>
    /// <returns>The number of draws.</returns>
    private long AddDraws(int workers, CancellationToken cancellationToken)
    {
        var most = Math.Max(FewestDraws, DrawsPerValue * _layout.Count);
        var parts = new List<(AnsweredSet Set, int Draws, int Part)>();
        var total = 0L;
        foreach (var set in AnsweredSet.Find(_answers.Data))
        {
            var count = (int)Math.Ceiling(most * ((double)set.People / _answers.Data.PersonCount));
            total += count;
            for (var part = 0; part * DrawsPerPart < count; part++)
            {
                parts.Add((set, count, part));
            }
        }

        var simulator = new AnswerSimulator(_answers, _layout);
        for (var start = 0; start < parts.Count;)
        {
            var (end, numbers) = (start, 0L);
            while (end < parts.Count && (end == start || numbers < BatchNumbers))
            {
                numbers += (long)Math.Min(DrawsPerPart, parts[end].Draws) *
                    (2 * parts[end].Set.Items.Length + _answers.Likelihood.NodeCount);
                end++;
            }

            // Add the products in order, so that the sums do not depend on the number of threads.
            var from = start;
            var batch = new Products[end - start];
            ReplicateLoop.Run(batch.Length, workers, () => simulator, (i, source) =>
            {
                var (set, count, part) = parts[from + i];
                batch[i] = Multiply(source.Draw(set, count, part, DrawsPerPart, keepsFunctions: false));
            }, finish: null, progress: null, cancellationToken);
            foreach (var products in batch)
            {
                Add(products);
            }

            start = end;
        }

        return total;
    }

    private Products Multiply(AnswerDraws draws)
    {
        var nodes = _answers.Likelihood.NodeCount;
        var rows = draws.Rows.Length;
        var derivatives = new double[2 * draws.Count];
        var (fitted, cross, own) = (new double[rows * rows], new double[2 * rows], new double[4]);
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(draws.AllWeights,
            new ReadOnlyTensorSpan<double>(_functions[draws.Set.Curve], [nodes, 2], []),
            new TensorSpan<double>(derivatives, [draws.Count, 2], []));
        var all = new ReadOnlyTensorSpan<double>(derivatives, [draws.Count, 2], []);
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(draws.AllDerivatives, draws.AllDerivatives,
            new TensorSpan<double>(fitted, [rows, rows], []), draws.People, 0, transposeLeft: true);
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(all, draws.AllDerivatives,
            new TensorSpan<double>(cross, [2, rows], []), draws.People, 0, transposeLeft: true);
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(all, all, new TensorSpan<double>(own, [2, 2], []), draws.People, 0,
            transposeLeft: true);
        return new Products(draws.Set.Curve, draws.Rows, fitted, cross, own);
    }

    private void Add(Products products)
    {
        var rows = products.Rows;
        for (var i = 0; i < rows.Length; i++)
        {
            AddTo(_fitted.AsSpan(rows[i] * _layout.Count, _layout.Count), rows, products.Fitted.AsSpan(i * rows.Length));
        }

        for (var function = 0; function < 2; function++)
        {
            AddTo(_cross.AsSpan((2 * products.Curve + function) * _layout.Count, _layout.Count), rows,
                products.Cross.AsSpan(function * rows.Length));
        }

        var own = _own.AsSpan(4 * products.Curve, 4);
        PinnedPrimitives.Add(own, products.Own, own);

        static void AddTo(Span<double> target, int[] rows, ReadOnlySpan<double> values)
        {
            for (var i = 0; i < rows.Length; i++)
            {
                target[rows[i]] += values[i];
            }
        }
    }

    private Evidence[] Solve(long draws)
    {
        var results = new Evidence[_functions.Length];
        Array.Fill(results, Evidence.None);
        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(_fitted, [_layout.Count, _layout.Count], []),
            Triangle.Lower, out var factor))
        {
            return results;
        }

        // With so many draws, the values of the fit explain this part of any derivative by chance.
        var correction = draws / (double)(draws - _layout.Count);
        var first = new double[_layout.Count];
        var second = new double[_layout.Count];
        for (var curve = 0; curve < results.Length; curve++)
        {
            factor.SolveLower(_cross.AsSpan(2 * curve * _layout.Count, _layout.Count), first);
            factor.SolveLower(_cross.AsSpan((2 * curve + 1) * _layout.Count, _layout.Count), second);
            var own = _own.AsSpan(4 * curve, 4);
            var variance = (
                First: correction * (own[0] - PinnedPrimitives.SumOfSquares<double>(first)),
                Cross: correction * (own[1] - PinnedPrimitives.Dot<double>(first, second)),
                Second: correction * (own[3] - PinnedPrimitives.SumOfSquares<double>(second)));
            var determinant = variance.First * variance.Second - variance.Cross * variance.Cross;
            if (!(variance.First > SmallestShare * own[0] && determinant > SmallestShare * variance.First * own[3]))
            {
                continue;
            }

            var counts = _answers.Likelihood.GetCurveCounts(curve);
            var (firstSum, secondSum) = (0.0, 0.0);
            for (var node = 0; node < counts.Length; node++)
            {
                firstSum += counts[node] * _functions[curve][2 * node];
                secondSum += counts[node] * _functions[curve][2 * node + 1];
            }

            results[curve] = new Evidence(
                (variance.Second * firstSum - variance.Cross * secondSum) / determinant,
                (variance.First * secondSum - variance.Cross * firstSum) / determinant, firstSum, secondSum, variance);
        }

        return results;
    }

    /// <summary>What the answers say about the shape of a curve.</summary>
    /// <param name="Tilt">The first number that bends the curve, one step from 0 toward the best value.</param>
    /// <param name="Split">The second number.</param>
    /// <param name="First">The derivative of the log likelihood for the first number.</param>
    /// <param name="Second">The derivative for the second number.</param>
    /// <param name="Variance">
    /// The variances of the two derivatives, with their covariance between them, after the other values take up their part.
    /// </param>
    internal readonly record struct Evidence(double Tilt, double Split, double First, double Second,
        (double First, double Cross, double Second) Variance)
    {
        /// <summary>The evidence if the answers cannot tell.</summary>
        internal static Evidence None =>
            new(double.NaN, double.NaN, double.NaN, double.NaN, (double.NaN, double.NaN, double.NaN));

        /// <summary>
        /// How often chance alone would give a result at least this far from the normal curve, or NaN if the answers cannot tell. The
        /// statistic has a chi-squared distribution with two degrees of freedom if the curve is right.
        /// </summary>
        internal double PValue => double.IsNaN(First)
            ? double.NaN
            : new ChiSquaredDistribution(2).UpperProbability(Tilt * First + Split * Second);
    }

    private sealed record Products(int Curve, int[] Rows, double[] Fitted, double[] Cross, double[] Own);
}
