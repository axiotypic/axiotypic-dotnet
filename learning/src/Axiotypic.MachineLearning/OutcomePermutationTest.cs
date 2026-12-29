// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>How often a whole procedure scores at least as well after outcomes exchange places.</summary>
/// <remarks>
/// <para>A small p-value is evidence against the hypothesis that the outcomes could exchange places under
/// <see cref="Exchange"/>. It is not the probability that the hypothesis is true.</para>
/// <para>It does not estimate the error on new data. The p-value depends on the number of rows as well as on how well the
/// model predicts, so a model that predicts badly can still have a small one. If a search chose the plan on the same rows
/// that give <see cref="ObservedScore"/>, that score is also too good. The test allows for this because every permutation
/// makes the same kind of choice, but the score itself stays too good. Use <c>Validation.EvaluateSelection</c> or
/// untouched rows to estimate the error.</para>
/// </remarks>
public sealed class OutcomePermutationTest
{
    private readonly ExchangeUnits _units;

    internal OutcomePermutationTest(ValidationScore score, double observed, OutcomeExchange exchange, ExchangeUnits units,
        ulong seed, bool exact, double[] scores, PermutationFailure[] failures, OutcomeCancellation cancellation)
    {
        _units = units;
        Score = score;
        ObservedScore = observed;
        Exchange = exchange;
        Seed = seed;
        IsExact = exact;
        PermutedScores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
        Failures = ImmutableCollectionsMarshal.AsImmutableArray(failures);
        AsFavorable = CountAsFavorable(scores, observed, score.Best, cancellation);
    }

    /// <summary>Gets the score that was tested, with its name and direction.</summary>
    public ValidationScore Score { get; }

    /// <summary>Gets the procedure's score on the outcomes in their original places.</summary>
    public double ObservedScore { get; }

    /// <summary>Gets the rule for which outcomes could exchange places.</summary>
    public OutcomeExchange Exchange { get; }

    /// <summary>Gets the seed of the shuffles and of every call of the procedure, including when generated automatically.</summary>
    /// <remarks>An exact test draws no shuffles, but the procedure still uses the seed.</remarks>
    public ulong Seed { get; }

    /// <summary>Gets whether the test evaluated every allowed order once, including the original one.</summary>
    /// <remarks>If not, it drew orders at random with replacement.</remarks>
    public bool IsExact { get; }

    /// <summary>Gets the number of permutations, including failed ones.</summary>
    public int Permutations => PermutedScores.Count;

    /// <summary>Gets the score of each permutation in order, with NaN for a failed one.</summary>
    /// <remarks>In an exact test, permutation 0 is the original order and has the observed score.</remarks>
    public IReadOnlyList<double> PermutedScores { get; }

    /// <summary>Gets the number of permutations known to score at least as well as the original order, including ties.</summary>
    /// <remarks>
    /// Differences that rounding can explain are ties, by the same rule as in <see cref="Statistics.PermutationTest"/>.
    /// That is a difference of up to about 2e-14 times the size of the observed score. Unless both scores are whole
    /// numbers, it is also one of up to 1e-10 times the smaller of that size and the range of the finite scores.
    /// </remarks>
    public int AsFavorable { get; }

    /// <summary>Gets the failed permutations in order. They still count in <see cref="Permutations"/>.</summary>
    public IReadOnlyList<PermutationFailure> Failures { get; }

    /// <summary>Gets the p-value, or NaN if a permutation failed.</summary>
    /// <remarks>
    /// With b permutations as favorable out of B, this is b / B for an exact test and (b + 1) / (B + 1) for random draws.
    /// The second form counts the original order as one of the draws, so the result is never zero. See
    /// <see href="https://doi.org/10.2202/1544-6115.1585">Phipson and Smyth (2010)</see>. If a permutation failed, use
    /// <see cref="LowerBound"/> and <see cref="UpperBound"/>.
    /// </remarks>
    public double PValue => Failures.Count == 0 ? LowerBound : double.NaN;

    /// <summary>Gets the p-value if no failed permutation had been as favorable.</summary>
    public double LowerBound => Probability(AsFavorable);

    /// <summary>Gets the p-value if every failed permutation had been as favorable.</summary>
    public double UpperBound => Probability(AsFavorable + Failures.Count);

    /// <summary>Returns, for each row, the source row whose outcome it had in one permutation.</summary>
    /// <remarks>Use this to repeat a permutation, such as a failed one. Give row i the original outcome at the i-th index,
    /// and run the procedure with <see cref="Seed"/>. For a group, the index is the first row of the other group.</remarks>
    /// <param name="permutation">The zero-based position in <see cref="PermutedScores"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such permutation.</exception>
    public IReadOnlyList<int> SourceRows(int permutation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(permutation);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(permutation, Permutations);
        return ImmutableCollectionsMarshal.AsImmutableArray(_units.SourceRows(permutation, IsExact, Seed));
    }

    private double Probability(int count) =>
        IsExact ? (double)count / Permutations : (count + 1.0) / (Permutations + 1.0);

    // These are the ties of PermutationTest in Statistics, which explains the two allowances. A score can be infinite,
    // such as the log loss of a certain prediction that is wrong. It has an order but no rounding error.
    private static int CountAsFavorable(double[] scores, double observed, BestScore best, OutcomeCancellation cancellation)
    {
        var size = Math.Abs(observed);
        var (lowest, highest) = (observed, observed);
        for (var i = 0; i < scores.Length; i++)
        {
            cancellation.Check(i);
            var score = scores[i];
            if (double.IsFinite(score))
            {
                (lowest, highest) = (Math.Min(lowest, score), Math.Max(highest, score));
            }
        }

        var rounding = 100.0 / (1L << 52) * size;
        var decimals = 1e-10 * Math.Min(size, highest - lowest);
        var count = 0;
        for (var i = 0; i < scores.Length; i++)
        {
            cancellation.Check(i);
            var score = scores[i];
            if (best == BestScore.Smallest && score <= observed || best == BestScore.Largest && score >= observed
                || IsTie(score))
            {
                count++;
            }
        }

        return count;

        bool IsTie(double score)
        {
            var difference = Math.Abs(score - observed);
            return double.IsFinite(observed) && (difference <= rounding
                || difference <= decimals && !(double.IsInteger(observed) && double.IsInteger(score)));
        }
    }
}
