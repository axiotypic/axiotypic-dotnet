// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// Turns one score per class into probabilities, pₖ = exp(sₖ) / Σ exp(sⱼ).
internal static class Softmax
{
    private const int Chunk = 256;

    // Below this, an exponential has fewer digits than usual, or rounds to 0.
    private const double SmallestOrdinary = -708;

    /// <summary>Replaces the scores of one row with its probabilities.</summary>
    /// <remarks>Only the differences between scores matter, so this subtracts the largest one first. No exponential can
    /// then overflow. The largest score must be finite. Another can be negative infinity, which gives 0.</remarks>
    internal static void ToProbabilities(Span<double> scores)
    {
        PinnedPrimitives.Subtract(scores, TensorPrimitives.Max<double>(scores), scores);
        if (TensorPrimitives.Min<double>(scores) < SmallestOrdinary)
        {
            DivideWithTiny(scores);
            return;
        }

        ExponentialKernels.Exp<double>(scores, scores);
        PinnedPrimitives.Divide(scores, PinnedPrimitives.Sum<double>(scores), scores);
    }

    // A tiny exponential is rounded to few digits. Dividing it would round it again, and could turn a positive
    // probability into 0. So subtract the logarithm of the sum first, and round once.
    private static void DivideWithTiny(Span<double> scores)
    {
        Span<double> differences = scores.Length <= Chunk ? stackalloc double[scores.Length] : new double[scores.Length];
        scores.CopyTo(differences);
        ExponentialKernels.Exp<double>(scores, scores);
        var sum = PinnedPrimitives.Sum<double>(scores);
        PinnedPrimitives.Divide(scores, sum, scores);
        var log = Math.Log(sum);
        for (var i = 0; i < scores.Length; i++)
        {
            if (differences[i] < SmallestOrdinary)
            {
                scores[i] = Math.Exp(differences[i] - log);
            }
        }
    }

    /// <summary>Writes the probabilities of many rows, and how far they are from certainty about the right class.</summary>
    /// <remarks>
    /// A residual is the probability of the class, less 1 for the class of the row. It is the derivative of the log loss
    /// with respect to the score. For the class of the row, it comes from the probabilities of the others. A small one
    /// therefore keeps its digits.
    /// </remarks>
    /// <param name="scores">The finite scores, with all rows of the first class before those of the next.</param>
    /// <param name="labels">The position of the class of each row.</param>
    /// <param name="probabilities">Receives the probabilities in the same layout.</param>
    /// <param name="residuals">Receives the residuals in the same layout.</param>
    internal static void ToProbabilities(ReadOnlySpan<double> scores, ReadOnlySpan<int> labels, Span<double> probabilities,
        Span<double> residuals)
    {
        var rows = labels.Length;
        Span<double> buffer = stackalloc double[Chunk];
        Span<double> own = stackalloc double[Chunk];
        for (var first = 0; first < rows; first += Chunk)
        {
            var length = Math.Min(rows - first, Chunk);
            var largest = buffer[..length];
            scores.Slice(first, length).CopyTo(largest);
            for (var start = first + rows; start < scores.Length; start += rows)
            {
                PinnedPrimitives.Max(largest, scores.Slice(start, length), largest);
            }

            for (var start = first; start < scores.Length; start += rows)
            {
                var part = probabilities.Slice(start, length);
                PinnedPrimitives.Subtract(scores.Slice(start, length), largest, part);
                ExponentialKernels.Exp<double>(part, part);
                part.CopyTo(residuals[start..]);
            }

            for (var i = 0; i < length; i++)
            {
                ref var residual = ref residuals[labels[first + i] * rows + first + i];
                (own[i], residual) = (residual, 0);
            }

            var others = buffer[..length];
            others.Clear();
            for (var start = first; start < scores.Length; start += rows)
            {
                PinnedPrimitives.Add(others, residuals.Slice(start, length), others);
            }

            for (var i = 0; i < length; i++)
            {
                residuals[labels[first + i] * rows + first + i] = -others[i];
            }

            var totals = own[..length];
            PinnedPrimitives.Add(totals, others, totals);
            for (var start = first; start < scores.Length; start += rows)
            {
                PinnedPrimitives.Divide(probabilities.Slice(start, length), totals, probabilities.Slice(start, length));
                PinnedPrimitives.Divide(residuals.Slice(start, length), totals, residuals.Slice(start, length));
            }
        }
    }

    /// <summary>Returns how much the summed log loss changes when every score moves away from a starting value.</summary>
    /// <remarks>
    /// For small relative moves, use the starting probabilities and the differences between moves. For large
    /// relative moves, find the leading class before and after the step. Both formulas avoid subtracting two
    /// rounded losses, which can hide a change.
    /// </remarks>
    /// <param name="starts">The finite starting scores, with all rows of the first class before those of the next.</param>
    /// <param name="probabilities">The probabilities that the starting scores give, in the same layout.</param>
    /// <param name="moves">What to add to each score, in the same layout.</param>
    /// <param name="labels">The position of the class of each row.</param>
    /// <param name="likeliest">The position of the largest starting score of each row.</param>
    internal static double LossChange(ReadOnlySpan<double> starts, ReadOnlySpan<double> probabilities,
        ReadOnlySpan<double> moves, ReadOnlySpan<int> labels, ReadOnlySpan<int> likeliest)
    {
        // The loss of a row with label y is log(Σ exp(sₖ)) − s_y. With m the likeliest class, moves of dₖ change it by
        // d_m − d_y + log(1 + Σ pₖ (exp(dₖ − d_m) − 1)). The term for m is zero, and p_m is at least one over the number
        // of classes. So the logarithm never cancels by more than that factor.
        var rows = labels.Length;
        Span<double> likeliestMoves = stackalloc double[Chunk];
        Span<double> relative = stackalloc double[Chunk];
        Span<double> largest = stackalloc double[Chunk];
        Span<double> growth = stackalloc double[Chunk];
        Span<double> terms = stackalloc double[Chunk];
        Span<double> scratch = stackalloc double[Chunk];
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var first = 0; first < rows; first += Chunk)
        {
            var length = Math.Min(rows - first, Chunk);
            for (var i = 0; i < length; i++)
            {
                likeliestMoves[i] = moves[likeliest[first + i] * rows + first + i];
            }

            largest.Clear();
            growth.Clear();
            for (var start = first; start < moves.Length; start += rows)
            {
                PinnedPrimitives.Subtract(moves.Slice(start, length), likeliestMoves[..length], relative);
                LogisticLoss.WriteExpMinusOne(relative[..length], terms, scratch);
                PinnedPrimitives.MultiplyAdd(terms[..length], probabilities.Slice(start, length), growth[..length], growth);
                PinnedPrimitives.Abs(relative[..length], relative);
                PinnedPrimitives.Max(largest[..length], relative[..length], largest);
            }

            LogisticLoss.WriteLogOnePlus(growth[..length], terms, scratch);
            var part = 0.0;
            for (var i = 0; i < length; i++)
            {
                var row = first + i;
                part += largest[i] > LogisticLoss.LargeMove
                    ? LargeChange(starts, moves, row, labels[row], likeliest[row], rows)
                    : likeliestMoves[i] - moves[labels[row] * rows + row] + terms[i];
            }

            sum.Add(part);
        }

        return sum.GetSum();
    }

    private static double LargeChange(ReadOnlySpan<double> starts, ReadOnlySpan<double> moves, int row,
        int label, int likeliest, int rows)
    {
        var before = likeliest * rows + row;
        var after = before;
        for (var i = row; i < starts.Length; i += rows)
        {
            if (!double.IsFinite(starts[i] + moves[i]))
            {
                return double.NaN;
            }

            if (DifferenceOfSums(starts[i], moves[i], starts[after], moves[after]) > 0)
            {
                after = i;
            }
        }

        // Accumulate the change separately. A tied leader can hide a small term in both sums.
        var oldSum = 0.0;
        var newSum = 0.0;
        var change = new NeumaierSum<double>();
        for (var i = row; i < starts.Length; i += rows)
        {
            var oldGap = starts[i] - starts[before];
            var newGap = DifferenceOfSums(starts[i], moves[i], starts[after], moves[after]);
            var oldTerm = Math.Exp(oldGap);
            var newTerm = Math.Exp(newGap);
            oldSum += oldTerm;
            newSum += newTerm;

            var relative = before == after ? moves[i] - moves[before] : newGap - oldGap;
            if (Math.Abs(relative) < 1)
            {
                // Use the larger term in either direction so that exchanging two scores cancels exactly.
                change.Add(relative > 0
                    ? -newTerm * GammaFunctions.ExpMinusOne(-relative)
                    : oldTerm * GammaFunctions.ExpMinusOne(relative));
            }
            else
            {
                change.Add(newTerm);
                change.Add(-oldTerm);
            }
        }

        // The starting score of the true class cancels. If the leader stays the same, its score cancels too.
        var own = label * rows + row;
        var linear = after == before
            ? moves[after] - moves[own]
            : DifferenceOfSums(starts[after], moves[after], starts[before], moves[own]);
        if (!double.IsFinite(linear))
        {
            // The old leader plus the move of the true class can overflow. So can the difference
            // of the rounded sums, before we correct it. Round only once in either case.
            var exact = ExactProductSum.Difference(starts[after], starts[before]);
            exact.Add(ExactProductSum.Difference(moves[after], moves[own]));
            linear = exact.GetSum();
        }

        // Take the log of the larger sum divided by the smaller so the argument never approaches -1.
        var delta = change.GetSum();
        var logChange = delta >= 0
            ? GammaFunctions.LogOnePlus(delta / oldSum)
            : -GammaFunctions.LogOnePlus(-delta / newSum);
        return linear + logChange;
    }

    // A large common offset can round two different scores to the same value, hiding a change of leader.
    private static double DifferenceOfSums(double a, double b, double c, double d)
    {
        var left = a + b;
        var right = c + d;
        var error = FloatingPointSummation<double>.RoundingError(a, b, left)
            - FloatingPointSummation<double>.RoundingError(c, d, right);
        return (left - right) + error;
    }
}
