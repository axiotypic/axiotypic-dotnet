// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // Compare complete training densities at the same sampler coordinates. Adding only the new row's
    // likelihood would omit changes to earlier factors when the builder learns a new center or scale.
    internal ImportanceWeights? ForecastWeights(CompiledModel next, Posterior source, CancellationToken token)
    {
        if (!Parameters.SequenceEqual(next.Parameters))
        {
            return null;
        }

        var inputs = Bind(source, token);
        var ratios = new double[checked(source.Chains * source.Draws)];
        var position = new double[CoordinateCount];
        var workspace = new double[Math.Max(WorkspaceLength, next.WorkspaceLength)];
        var index = 0;
        for (var chain = 0; chain < source.Chains; chain++)
        {
            for (var draw = 0; draw < source.Draws; draw++)
            {
                token.ThrowIfCancellationRequested();
                RestorePosition(inputs, position, chain, draw);
                var previous = EvaluateDensity(position, workspace);
                var current = next.EvaluateDensity(position, workspace);
                var ratio = current - previous;
                if (!double.IsFinite(ratio))
                {
                    return null;
                }

                ratios[index++] = ratio;
            }
        }

        return new ImportanceWeights(ratios, source, smooth: true, token);
    }

    // The held-out expressions belong to the current split. Reuse an earlier fit only after
    // ForecastWeights has checked that the parameter blocks have identical coordinates.
    internal (double Score, IReadOnlyList<double>? Predictions) ScoreForecast(Posterior source, ValidationModel model,
        double[]? weights, CancellationToken token)
    {
        var heldOut = model.HeldOut!;
        var inputs = Bind(source, token);
        var joint = new double[checked(source.Chains * source.Draws)];
        var sums = new CompensatedSum[heldOut.Terms.Length];
        (string Name, Expr Terms)[] factors = model.Mean is { } mean
            ? [(heldOut.Name, heldOut.Terms), (heldOut.Name, mean)]
            : [(heldOut.Name, heldOut.Terms)];
        EvaluateTerms(source, inputs, factors, (index, factor, values) =>
        {
            var weight = weights?[index] ?? 1.0 / joint.Length;
            if (factor == 0)
            {
                var logLikelihood = PredictiveScore.Total(values);
                if (heldOut.Kind == LikelihoodKind.Probability && logLikelihood > 0)
                {
                    throw new ArithmeticException("Invalid forecast log probability.");
                }

                joint[index] = logLikelihood + Math.Log(weight);
                return;
            }

            for (var i = 0; i < sums.Length; i++)
            {
                var expected = values[values.Length == 1 ? 0 : i] * (heldOut.Trials?[i] ?? 1);
                sums[i].Add(weight * expected);
            }
        }, token);

        var score = LogSumKernels.LogSumExp(joint);
        if (!double.IsFinite(score) || sums.Any(sum => !double.IsFinite(sum.Value)))
        {
            throw new ArithmeticException("The forecast gave a non-finite score or prediction.");
        }

        var predictions = model.Mean is null ? null : Array.AsReadOnly(Array.ConvertAll(sums, sum => sum.Value));
        return (heldOut.Kind == LikelihoodKind.Probability ? Math.Min(score, 0) : score, predictions);
    }
}
