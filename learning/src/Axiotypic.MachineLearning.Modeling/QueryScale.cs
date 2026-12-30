// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Applies the same query measurements to fitted and posterior formula comparisons.</summary>
internal sealed class QueryScale
{
    private readonly double[]? _offsets;
    private readonly double[]? _exposure;
    private readonly int[]? _trials;

    internal QueryScale(Family family, PredictionScale scale, int count,
        double[]? offsets, double[]? exposure, int[]? trials)
    {
        var valid = scale switch
        {
            PredictionScale.Mean => family == Family.Gaussian,
            PredictionScale.Probability or PredictionScale.ExpectedSuccesses => family == Family.Binomial,
            PredictionScale.ExpectedCount => family == Family.Poisson,
            PredictionScale.Rate => family == Family.Poisson && exposure is not null,
            PredictionScale.LinearPredictor => true,
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentException("Choose a scale for this response family. Rates require exposure.", nameof(scale));
        }

        if (offsets is not null && (offsets.Length != count || exposure is not null || offsets.Any(x => !double.IsFinite(x))))
        {
            throw new ArgumentException("Supply one finite offset per query and no exposure.", nameof(offsets));
        }

        if (exposure is not null && (exposure.Length != count || exposure.Any(x => !double.IsFinite(x) || x <= 0)))
        {
            throw new ArgumentException("Supply one positive finite exposure per query.", nameof(exposure));
        }

        if ((scale == PredictionScale.ExpectedSuccesses) != (trials is not null) ||
            (trials is not null && (trials.Length != count || trials.Any(x => x < 0))))
        {
            throw new ArgumentException("Supply one nonnegative trial count per query for expected successes only.", nameof(trials));
        }

        _offsets = offsets;
        _exposure = exposure;
        _trials = trials;
        Name = scale;
    }

    internal PredictionScale Name { get; }

    // A reference prediction can depend on the query. For instance, a probability of 0.4
    // gives 4 expected successes in 10 trials and 8 in 20. A rate always compares at unit
    // exposure, even when the query exposures differ.
    internal bool SharedBase => Name == PredictionScale.Rate || (_offsets is null && _exposure is null && _trials is null);

    internal Offset? BatchOffset(int query, int length)
    {
        if (_exposure is not null)
        {
            var values = new double[length];
            Array.Fill(values, Name == PredictionScale.Rate ? 1 : _exposure[query]);
            return Offset.LogExposure(values);
        }

        if (_offsets is not null)
        {
            var values = new double[length];
            Array.Fill(values, _offsets[query]);
            return Offset.Fixed(values);
        }

        return null;
    }

    // PredictMean gives a probability for one trial, regardless of the training denominators.
    internal double[] ApplyTrials(double[] scores, int query, DesignMatrix design, CoefficientVector coefficients, Offset? offset)
    {
        if (_trials is null)
        {
            return scores;
        }

        var trials = _trials[query];
        for (var i = 0; i < scores.Length; i++)
        {
            // Only a probability in the far tail needs the log odds.
            var logOdds = double.IsNormal(scores[i]) ? 0
                : Axiotypic.Statistics.Modeling.NumericInput.Dot(design.RowSpan(i), coefficients.AsReadOnlySpan()) +
                    (offset?.Values[i] ?? 0);
            scores[i] = RegressionSpec.ExpectedSuccesses(scores[i], logOdds, trials);
        }

        return scores;
    }
}
