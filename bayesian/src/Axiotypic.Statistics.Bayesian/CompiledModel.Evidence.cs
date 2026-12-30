// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Integrates named observations in declaration order over independent draws from the joint prior.</summary>
    /// <param name="draws">Number of prior draws, at least two.</param>
    /// <param name="seed">Seed for <see cref="SamplePrior"/>.</param>
    /// <param name="transformation">Common response transformation, including its parameters, or "identity".</param>
    /// <param name="minimumEffectiveSampleSize">Minimum effective weight count required after every batch.</param>
    /// <param name="cancellationToken">Cancels drawing and evaluation.</param>
    /// <remarks>
    /// Identify every batch with <see cref="Model.IdentifyObservations"/>. Use unique keys across batches.
    /// The declared scale includes units. Each built-in likelihood supplies a density or a probability mass
    /// on that scale. The transformation is a comparison label. It does not transform data or add a Jacobian.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The model lacks observations with unique keys,
    /// uses custom log factors or requires a prior or likelihood outside the supported built-in distributions.</exception>
    /// <exception cref="ArithmeticException">A log likelihood or evidence is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two draws, or the minimum
    /// effective sample size is nonfinite or less than two.</exception>
    /// <exception cref="ArgumentException">The response transformation is blank.</exception>
    /// <example>
    /// With a uniform prior on the success probability, all five counts from zero to four
    /// are equally likely in four trials. The evidence for observing three successes is
    /// therefore 1/5. The estimate should be close to 0.2.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var model = new Model();
    /// var p = model.Parameter("p", new Beta(1, 1));
    /// model.Observe("hits", new Binomial(p), Response.Binomial([3], 4));
    /// model.IdentifyObservations(new ObservationTarget("hits", ["A"], "successes", "four trials"));
    /// var result = model.Compile().EstimateEvidence(10_000, 42, "identity");
    /// if (result.Passed)
    ///     Console.WriteLine(Math.Exp(result.LogEvidence));
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// let p = model.Parameter("p", Beta(1., 1.))
    /// model.Observe("hits", Binomial(p), Response.Binomial(ReadOnlySpan [| 3 |], 4))
    /// let target = ObservationTarget("hits", ReadOnlySpan [| "A" |], "successes", "four trials")
    /// model.IdentifyObservations target
    /// let result = model.Compile().EstimateEvidence(10_000, 42UL, "identity")
    /// if result.Passed then
    ///     printfn "%g" (exp result.LogEvidence)
    /// </code>
    /// </example>
    public ModelEvidence EstimateEvidence(int draws, ulong seed, string transformation,
        double minimumEffectiveSampleSize = 100, CancellationToken cancellationToken = default)
        => IntegrateEvidence(draws, seed, transformation, minimumEffectiveSampleSize, cancellationToken).Evidence;

    internal (ModelEvidence Evidence, PriorDraws Prior, ImportanceWeights Weights) IntegrateEvidence(
        int draws, ulong seed, string transformation, double minimumEffectiveSampleSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(draws, 2);
        ArgumentException.ThrowIfNullOrWhiteSpace(transformation);
        if (!double.IsFinite(minimumEffectiveSampleSize) || minimumEffectiveSampleSize < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumEffectiveSampleSize));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var targets = EvidenceTargets();
        var prior = SamplePrior(draws, seed, cancellationToken);
        var inputs = Bind(prior, cancellationToken);
        var batches = new EvidenceBatch[targets.Length];
        var logWeights = new double[draws];
        Array.Fill(logWeights, -Math.Log(draws));
        var remainders = new double[draws];
        var joint = new double[draws];
        ImportanceWeights? weights = null;
        var total = new CompensatedSum();
        for (var i = 0; i < batches.Length; i++)
        {
            var observed = _observations[i];
            EvaluateTerms(prior, inputs, [(observed.Name, observed.Terms)], (index, _, terms) =>
            {
                joint[index] = PredictiveScore.Total(terms);
            }, cancellationToken);

            var increment = UpdateEvidence(logWeights, joint, remainders);
            total.Add(increment);
            if (!double.IsFinite(total.Value))
            {
                throw new OverflowException("The cumulative log evidence overflowed.");
            }

            // Preserve log weights even when the corresponding probability rounds to zero.
            var previous = weights?.Normalized;
            weights = new ImportanceWeights(logWeights, prior, smooth: false, cancellationToken);
            batches[i] = new EvidenceBatch(targets[i], increment, weights, previous, minimumEffectiveSampleSize);
        }

        return (new ModelEvidence(transformation, batches, total.Value), prior, weights!);
    }

    // A batch contributes E[likelihood | earlier batches]. Keep the same joint draw across all observations.
    internal static double UpdateEvidence(Span<double> logWeights, ReadOnlySpan<double> joint, Span<double> remainders)
    {
        var peak = double.NegativeInfinity;
        for (var i = 0; i < joint.Length; i++)
        {
            logWeights[i] = Add(logWeights[i], joint[i], ref remainders[i]);
            peak = Math.Max(peak, logWeights[i]);
        }

        if (!double.IsFinite(peak))
        {
            throw new ArithmeticException("The evidence cannot be resolved on the supplied draws.");
        }

        // Center before adding the log ratio sum. Even the largest log weight may have a remainder.
        for (var i = 0; i < joint.Length; i++)
        {
            logWeights[i] = Add(logWeights[i], -peak, ref remainders[i]);
        }

        var (maximum, logRatioSum) = LogSumKernels.LogSumExpParts(logWeights);
        for (var i = 0; i < joint.Length; i++)
        {
            var centered = Add(logWeights[i], -maximum, ref remainders[i]);
            logWeights[i] = Add(centered, -logRatioSum, ref remainders[i]);
        }

        var increment = new CompensatedSum(peak);
        increment.Add(maximum);
        increment.Add(logRatioSum);
        return increment.Value;

        // A large negative likelihood can hide the earlier odds until another batch cancels it.
        // Keep the low part through normalization and across batches. Minus infinity stays excluded.
        static double Add(double value, double term, ref double remainder)
        {
            var sum = value + term;
            if (!double.IsFinite(sum))
            {
                return sum;
            }

            var error = remainder + FloatingPointSummation<double>.RoundingError(value, term, sum);
            var result = sum + error;
            remainder = FloatingPointSummation<double>.RoundingError(sum, error, result);
            return result;
        }
    }

    private ScoringTarget[] EvidenceTargets()
    {
        if (_priors is null || _priors.Any(p => p == default || p.Distribution is CustomDistribution ||
            p.Columns?.Any(column => column is CustomDistribution) == true))
        {
            throw new InvalidOperationException("Evidence requires proper built-in priors and no custom log factors.");
        }

        if (_observations.Length == 0)
        {
            throw new InvalidOperationException("Evidence requires observed data.");
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        var nextOutcome = 0;
        return Array.ConvertAll(_observations, observed =>
        {
            // Observations occur in declaration order among any prediction-only outcomes.
            while (_outcomes[nextOutcome].Name != observed.Name)
            {
                nextOutcome++;
            }

            var outcome = _outcomes[nextOutcome++];
            // The caller chooses the name of a custom distribution, so look at its type.
            if (observed.ScoresOnly || observed.Continuous is CustomDistribution || outcome.Counts is CustomCountDistribution)
            {
                throw new InvalidOperationException("Evidence requires normalized built-in likelihoods.");
            }

            var target = observed.Target ?? throw new InvalidOperationException(
                $"Use IdentifyObservations to declare the rows, units and conditioning rule for '{observed.Name}'.");
            foreach (var key in target.RowKeys)
            {
                if (!keys.Add(key))
                {
                    throw new InvalidOperationException($"Repeated evidence for observation '{key}'.");
                }
            }

            return new ScoringTarget(observed.Name, observed.Kind, observed.Data, observed.Trials, null,
                observed.UpperCounts, observed.Terms.Multivariate?.Columns ?? 1, target, observed.Ranges, observed.Selection);
        });
    }
}
