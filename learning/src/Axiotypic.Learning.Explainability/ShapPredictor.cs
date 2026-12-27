// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Explainability;

/// <summary>Scores batches on the requested scale and records the work for one explanation.</summary>
internal sealed class ShapPredictor
{
    private delegate void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    private readonly Predict _predict;

    internal ShapPredictor(IRegressionModel model)
    {
        _predict = model.PredictInto;
        Width = model.FeatureCount;
        AcceptsMissing = model.AcceptsMissingFeatures;
        Output = ShapOutput.Prediction;
    }

    internal ShapPredictor(IBinaryClassificationModel model, ShapOutput output)
    {
        _predict = output switch
        {
            ShapOutput.Probability => model.PredictProbabilitiesInto,
            ShapOutput.LogOdds => model.PredictLogOddsInto,
            _ => throw new ArgumentOutOfRangeException(nameof(output)),
        };
        Width = model.FeatureCount;
        AcceptsMissing = model.AcceptsMissingFeatures;
        Output = output;
        PositiveLabel = model.LabelRule.PositiveLabel;
    }

    internal int Width { get; }
    internal bool AcceptsMissing { get; }
    internal ShapOutput Output { get; }
    internal double? PositiveLabel { get; }
    internal long EvaluationCount { get; private set; }
    internal long BatchCount { get; private set; }

    // A batch contains reference rows, queries, or reference rows mixed with one fixed query.
    internal void Score(in ReadOnlyTensorSpan<double> features, Span<double> destination,
        int? reference, int? query, int? subset, CancellationToken token)
    {
        try
        {
            _predict(features, destination);
        }
        catch (OverflowException error)
        {
            // RegressionModel checks its own output buffer. Keep the cause and avoid a second model call.
            CheckScores(destination, reference, query, subset, error);
            throw;
        }

        token.ThrowIfCancellationRequested();
        CheckScores(destination, reference, query, subset, null);
        BatchCount++;
        EvaluationCount += destination.Length;
    }

    private static void CheckScores(ReadOnlySpan<double> scores, int? reference, int? query,
        int? subset, OverflowException? cause)
    {
        for (var row = 0; row < scores.Length; row++)
        {
            if (double.IsFinite(scores[row]))
            {
                continue;
            }

            var source = query is null ? $"reference row {reference + row}"
                : reference is null ? $"query row {query + row}"
                : $"query row {query}, reference row {reference + row}, subset {subset}";
            var message = $"Nonfinite prediction for {source}.";
            if (cause is not null)
            {
                throw new OverflowException(message, cause);
            }

            throw new ArithmeticException(message);
        }
    }
}
