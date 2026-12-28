// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Learning.Modeling;
using Axiotypic.Modeling;

namespace Axiotypic.Learning.Bayesian;

/// <summary>Applies one query's known measurements to all draws and all its comparisons.</summary>
internal sealed class PredictionScale
{
    private readonly RegressionSpec _spec;
    private readonly double[]? _offsets;
    private readonly double[]? _exposure;
    private readonly int[]? _trials;

    internal PredictionScale(RegressionSpec spec, FormulaShapOutput output, int count,
        double[]? offsets, double[]? exposure, int[]? trials)
    {
        var valid = output switch
        {
            FormulaShapOutput.Mean => spec.Response.Family == Family.Gaussian,
            FormulaShapOutput.Probability or FormulaShapOutput.ExpectedSuccesses => spec.Response.Family == Family.Binomial,
            FormulaShapOutput.ExpectedCount => spec.Response.Family == Family.Poisson,
            FormulaShapOutput.Rate => spec.Offset?.IsLogExposure == true,
            FormulaShapOutput.LinearPredictor => true,
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentException("Choose a scale for this response family. Rates require exposure.", nameof(output));
        }

        if ((spec.Offset?.IsLogExposure == false) != (offsets is not null) ||
            (offsets is not null && (offsets.Length != count || offsets.Any(x => !double.IsFinite(x)))))
        {
            throw new ArgumentException("Supply one finite offset per query only for a fixed offset.", nameof(offsets));
        }

        if ((spec.Offset?.IsLogExposure == true) != (exposure is not null) ||
            (exposure is not null && (exposure.Length != count || exposure.Any(x => !double.IsFinite(x) || x <= 0))))
        {
            throw new ArgumentException("Supply one positive finite exposure per query only for log exposure.", nameof(exposure));
        }

        if ((output == FormulaShapOutput.ExpectedSuccesses) != (trials is not null) ||
            (trials is not null && (trials.Length != count || trials.Any(x => x < 0))))
        {
            throw new ArgumentException("Supply one nonnegative trial count per query for expected successes only.", nameof(trials));
        }

        _spec = spec;
        _offsets = offsets;
        _exposure = exposure;
        _trials = trials;
        Output = output;
    }

    internal FormulaShapOutput Output { get; }

    // Unit rates have the same reference predictions for every query, even with different exposures.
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

    internal double[] Predict(DesignMatrix design, CoefficientVector coefficients, Offset? offset, int query)
    {
        if (_trials is null)
        {
            return Output == FormulaShapOutput.LinearPredictor
                ? _spec.LinearPredictor(design, coefficients, offset)
                : _spec.PredictMean(design, coefficients, offset);
        }

        var trials = _trials[query];
        var scores = _spec.LinearPredictor(design, coefficients, offset);
        for (var i = 0; i < scores.Length; i++)
        {
            var probability = _spec.InverseLink(scores[i]);
            if (trials > 1 && !double.IsNormal(probability))
            {
                // In the far negative tail the logistic denominator rounds to one. Multiply by
                // the trial count before the exponential can underflow to zero.
                var half = Math.Exp(scores[i] / 2);
                scores[i] = (trials * half) * half;
            }
            else
            {
                scores[i] = trials * probability;
            }
        }

        return scores;
    }
}
