// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Applies the same query measurements to fitted and posterior formula comparisons.</summary>
internal sealed class PredictionScale
{
    private readonly double[]? _offsets;
    private readonly double[]? _exposure;
    private readonly int[]? _trials;

    internal PredictionScale(Family family, FormulaShapOutput output, int count,
        double[]? offsets, double[]? exposure, int[]? trials)
    {
        var valid = output switch
        {
            FormulaShapOutput.Mean => family == Family.Gaussian,
            FormulaShapOutput.Probability or FormulaShapOutput.ExpectedSuccesses => family == Family.Binomial,
            FormulaShapOutput.ExpectedCount => family == Family.Poisson,
            FormulaShapOutput.Rate => family == Family.Poisson && exposure is not null,
            FormulaShapOutput.LinearPredictor => true,
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentException("Choose a scale for this response family. Rates require exposure.", nameof(output));
        }

        if (offsets is not null && (offsets.Length != count || exposure is not null || offsets.Any(x => !double.IsFinite(x))))
        {
            throw new ArgumentException("Supply one finite offset per query and no exposure.", nameof(offsets));
        }

        if (exposure is not null && (exposure.Length != count || exposure.Any(x => !double.IsFinite(x) || x <= 0)))
        {
            throw new ArgumentException("Supply one positive finite exposure per query.", nameof(exposure));
        }

        if ((output == FormulaShapOutput.ExpectedSuccesses) != (trials is not null) ||
            (trials is not null && (trials.Length != count || trials.Any(x => x < 0))))
        {
            throw new ArgumentException("Supply one nonnegative trial count per query for expected successes only.", nameof(trials));
        }

        _offsets = offsets;
        _exposure = exposure;
        _trials = trials;
        Output = output;
    }

    internal FormulaShapOutput Output { get; }

    // A rate always compares at unit exposure, even when the query exposures differ.
    internal bool SharedBase => Output == FormulaShapOutput.Rate || (_offsets is null && _exposure is null && _trials is null);

    internal Offset? BatchOffset(int query, int length)
    {
        if (_exposure is not null)
        {
            var values = new double[length];
            Array.Fill(values, Output == FormulaShapOutput.Rate ? 1 : _exposure[query]);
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
            if (trials > 1 && !double.IsNormal(scores[i]))
            {
                // The logistic denominator rounds to one in the far negative tail. Recover the
                // log odds only here and apply the trial count before the exponential underflows.
                var product = Axiotypic.Statistics.Modeling.NumericInput.Dot(design.RowSpan(i), coefficients.AsReadOnlySpan());
                var logOdds = product + (offset?.Values[i] ?? 0);
                var half = Math.Exp(logOdds / 2);
                scores[i] = (trials * half) * half;
            }
            else
            {
                scores[i] *= trials;
            }
        }

        return scores;
    }
}
