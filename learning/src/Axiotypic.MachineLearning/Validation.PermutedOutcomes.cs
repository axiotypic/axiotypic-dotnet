// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    /// <summary>Tests how often a whole procedure scores at least as well after outcomes exchange places.</summary>
    /// <remarks>
    /// <para>The procedure can validate one plan or run a whole search. It runs once on the original outcomes and again for
    /// each permutation. It must repeat every step that uses outcomes, including transforms, the choice of a plan or a
    /// threshold, and any split that balances classes. Everything else stays with its row, such as features, groups and
    /// weights. Every call gets the same seed, so a search tries the same settings, and a split that ignores the outcomes
    /// holds out the same rows.</para>
    /// <para>If the number of allowed orders is within the budget, the test evaluates each of them once and draws none.
    /// Otherwise it draws orders at random with replacement. Permutation i draws from
    /// <c>PhiloxStreams.Create(seed, RandomStreamOperation.LearningOutcomePermutation, job: i)</c>. The number of workers
    /// does not change the result.</para>
    /// <para>The test checks for cancellation before copying outcomes, during preparation and shuffling, immediately
    /// before each procedure call and before returning. A running procedure must check the token to stop early.
    /// The test waits for all workers to finish and returns no partial result on cancellation.</para>
    /// <para>Unless canceled, a permutation fails if the procedure throws or returns NaN. The result lists the
    /// failure. The p-value is NaN, with bounds for what it could be. See <see cref="OutcomePermutationTest"/> for what
    /// the p-value means and for why it does not estimate the error on new data.</para>
    /// </remarks>
    /// <param name="score">The score that the procedure returns. It gives the direction and a name for the report. Choose it
    /// before you see any results.</param>
    /// <param name="outcomes">One finite outcome or label per row. The call copies them.</param>
    /// <param name="exchange">Which outcomes can exchange places if the hypothesis is true.</param>
    /// <param name="procedure">Runs every step on the outcomes it receives and returns the score.</param>
    /// <param name="permutations">The most permutations to evaluate.</param>
    /// <param name="options">The seed of the whole test, and the most permutations to run at the same time. Each call of the
    /// procedure gets one worker.</param>
    /// <param name="cancellationToken">Stops the test without a partial result.</param>
    /// <exception cref="ArgumentException">An outcome is not finite, the rule does not suit the outcomes, a group has more
    /// than one outcome, or no outcome can exchange places with another one.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of permutations or workers is not positive.</exception>
    /// <exception cref="InvalidOperationException">The procedure threw on the original outcomes, or its score is
    /// NaN.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the test.</exception>
    public static OutcomePermutationTest TestPermutedOutcomes(ValidationScore score, double[] outcomes,
        OutcomeExchange exchange, OutcomeProcedure procedure, int permutations, FitOptions? options = null,
        CancellationToken cancellationToken = default) =>
        TestPermutedOutcomesCore(score, outcomes, exchange, procedure, permutations, options, null, cancellationToken);

    internal static OutcomePermutationTest TestPermutedOutcomesCore(ValidationScore score, double[] outcomes,
        OutcomeExchange exchange, OutcomeProcedure procedure, int permutations, FitOptions? options,
        Action<OutcomeStep>? observe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(outcomes);
        ArgumentNullException.ThrowIfNull(exchange);
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permutations);
        var run = FitOptions.Resolve(options);
        var cancellation = new OutcomeCancellation(observe, cancellationToken);
        cancellation.Check();
        double[] original = [.. outcomes];
        for (var row = 0; row < original.Length; row++)
        {
            cancellation.Visit(OutcomeStep.CheckOutcome, row);
            if (!double.IsFinite(original[row]))
            {
                throw new ArgumentException($"The outcome of row {row} is not finite.", nameof(outcomes));
            }
        }

        var units = exchange.Resolve(original, nameof(outcomes), nameof(exchange), cancellation);
        var seed = run.Seed!.Value;
        var settings = run with { MaxDegreeOfParallelism = 1 };
        var failures = new ConcurrentBag<PermutationFailure>();
        cancellation.Check();
        var observed = Score([.. original], null);

        var orders = units.Count(permutations, cancellation);
        var exact = orders.HasValue;
        cancellation.Check();
        var scores = new double[orders ?? permutations];
        ReplicateLoop.Run(scores.Length, run.MaxDegreeOfParallelism, () => scores, (index, results) =>
            results[index] = exact && index == 0 ? observed
                : Score(units.Permute(original, index, exact, seed, cancellation), index),
            finish: null, progress: null, cancellationToken);
        var result = new OutcomePermutationTest(score, observed, exchange, units, seed, exact, scores,
            [.. failures.OrderBy(failure => failure.Index)], cancellation);
        cancellation.Check();
        return result;

        double Score(double[] values, int? index)
        {
            Exception? failure = null;
            var value = double.NaN;
            cancellation.Check();
            try
            {
                value = procedure(values, settings, cancellationToken);
            }
#pragma warning disable CA1031 // The result reports whatever the caller's procedure throws.
            catch (Exception error)
#pragma warning restore CA1031
            {
                failure = error;
            }

            // A procedure can cancel and then throw without a token, or return an undefined score.
            cancellation.Check();
            if (double.IsNaN(value))
            {
                if (!index.HasValue)
                {
                    throw failure is null
                        ? new InvalidOperationException($"The score '{score.Name}' is NaN on the original outcomes.")
                        : new InvalidOperationException($"The procedure failed on the original outcomes: {failure.Message}", failure);
                }

                failures.Add(new PermutationFailure(index.Value, failure));
            }

            return value;
        }
    }
}
