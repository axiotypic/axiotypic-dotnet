// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

internal static class LogisticLoss
{
    private const int Chunk = 256;

    // For large steps, the exponential of the move can overflow. Use the two tails instead.
    internal const double LargeMove = 100;

    /// <summary>
    /// Returns how much the sum of <c>log(1 + exp(x))</c> changes when each x moves away from a starting value.
    /// </summary>
    /// <remarks>
    /// Subtracting two rounded losses can hide a change. For small moves the formula uses the starting probability
    /// and the move. A probability that rounds to zero can still hide a change. For large moves the calculation
    /// separates the linear part of the loss from the logarithmic correction.
    /// </remarks>
    /// <param name="starts">The finite starting value for each term.</param>
    /// <param name="moves">What to add to each starting value.</param>
    /// <param name="weights">The multiplier of each change, or an empty span to count each once.</param>
    internal static double Change(ReadOnlySpan<double> starts, ReadOnlySpan<double> moves,
        ReadOnlySpan<double> weights = default)
    {
        // With p = 1 / (1 + exp(−x)), a move of d changes a term by log(1 + p (exp(d) − 1)). If p is above one half, use
        // log(1 + exp(x)) = x + log(1 + exp(−x)) to work with 1 − p and −d instead. The logarithm then never cancels.
        Span<double> turnedStarts = stackalloc double[Chunk];
        Span<double> turnedMoves = stackalloc double[Chunk];
        Span<double> shares = stackalloc double[Chunk];
        Span<double> growth = stackalloc double[Chunk];
        Span<double> terms = stackalloc double[Chunk];
        Span<double> scratch = stackalloc double[Chunk];
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        while (!starts.IsEmpty)
        {
            var length = Math.Min(starts.Length, Chunk);
            for (var i = 0; i < length; i++)
            {
                turnedStarts[i] = -Math.Abs(starts[i]);
                turnedMoves[i] = starts[i] > 0 ? -moves[i] : moves[i];
            }

            ExponentialKernels.Sigmoid<double>(turnedStarts[..length], shares);
            WriteExpMinusOne(turnedMoves[..length], growth, scratch);
            PinnedPrimitives.Multiply(growth[..length], shares[..length], growth);
            WriteLogOnePlus(growth[..length], terms, scratch);
            var part = 0.0;
            for (var i = 0; i < length; i++)
            {
                var change = Math.Abs(moves[i]) > LargeMove ? LargeChange(starts[i], moves[i])
                    : starts[i] > 0 ? terms[i] + moves[i]
                    : terms[i];
                part += weights.IsEmpty ? change : weights[i] * change;
            }

            sum.Add(part);
            starts = starts[length..];
            moves = moves[length..];
            if (!weights.IsEmpty)
            {
                weights = weights[length..];
            }
        }

        return sum.GetSum();
    }

    // log(1 + exp(x)) = max(x, 0) + log(1 + exp(−|x|)). Keep the move itself when both
    // scores are positive. Adding it to a large starting score can lose it altogether.
    private static double LargeChange(double start, double move)
    {
        var end = start + move;
        var linear = start > 0 && end is > 0 and < double.PositiveInfinity
            ? move : Math.Max(end, 0) - Math.Max(start, 0);
        return linear + (Tail(end) - Tail(start));

        static double Tail(double x) => GammaFunctions.LogOnePlus(Math.Exp(-Math.Abs(x)));
    }

    // Double.ExpM1 in .NET 11 subtracts 1 from the exponential, and so loses the digits of a small result. This puts them
    // back. The rounded exponential u is the exact one of log(u), so (u − 1) / log(u) is accurate, and it hardly differs
    // from (exp(x) − 1) / x. See N. J. Higham, Accuracy and Stability of Numerical Algorithms, 2nd ed. (2002), section
    // 1.14.1, https://doi.org/10.1137/1.9780898718027.
    internal static void WriteExpMinusOne(ReadOnlySpan<double> x, Span<double> destination, Span<double> scratch)
    {
        ExponentialKernels.Exp(x, destination);
        PinnedPrimitives.Log(destination[..x.Length], scratch);
        for (var i = 0; i < x.Length; i++)
        {
            var difference = destination[i] - 1;
            destination[i] = difference == 0 ? x[i] : Math.Abs(x[i]) < 1 ? difference * x[i] / scratch[i] : difference;
        }
    }

    // Double.LogP1 has the same fault, and this is the same remedy. See theorem 4 in D. Goldberg, What every computer
    // scientist should know about floating-point arithmetic (1991), https://doi.org/10.1145/103162.103163.
    internal static void WriteLogOnePlus(ReadOnlySpan<double> x, Span<double> destination, Span<double> scratch)
    {
        PinnedPrimitives.Add(x, 1, scratch);
        PinnedPrimitives.Log(scratch[..x.Length], destination);
        for (var i = 0; i < x.Length; i++)
        {
            var difference = scratch[i] - 1;
            destination[i] = difference == 0 ? x[i] : Math.Abs(x[i]) < 1 ? destination[i] * x[i] / difference : destination[i];
        }
    }
}
