// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Scores batches on the requested scale and records the work for one explanation.</summary>
internal sealed class ShapPredictor
{
    private delegate void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    private readonly Predict _predict;
    private long _evaluations;
    private long _batches;

    internal ShapPredictor(IRegressionModel model)
    {
        LeastSquares = model as OrdinaryLeastSquaresRegressionModel;
        _predict = model.PredictInto;
        Ridge = (model as RidgeRegressionModel)?.Coefficients;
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
    internal OrdinaryLeastSquaresRegressionModel? LeastSquares { get; }
    internal RidgeCoefficients? Ridge { get; }
    internal bool AcceptsMissing { get; }
    internal ShapOutput Output { get; }
    internal double? PositiveLabel { get; }
    internal ShapProgress? Progress { get; set; }
    internal long EvaluationCount => _evaluations;
    internal long BatchCount => _batches;

    internal (double Center, double Remainder) Baseline(in ReadOnlyTensorSpan<double> reference,
        Span<double> buffer, CancellationToken token)
    {
        var total = new CompensatedTotal();
        var count = (int)reference.Lengths[0];
        var first = 0;
        while (first < count)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(count - first, buffer.Length);
            var scores = buffer[..length];
            Score(reference.Slice([first..(first + length), 0..]), scores, first, null, null, token);
            foreach (var score in scores)
            {
                total.Add(score);
            }

            first += length;
        }

        return total.Mean(count);
    }

    internal double Query(in ReadOnlyTensorSpan<double> rows, int row, Span<double> predictions, CancellationToken token)
    {
        Score(rows.Slice([row..(row + 1), 0..]), predictions.Slice(row, 1), null, row, null, token);
        return predictions[row];
    }

    // A batch contains reference rows, queries, or reference rows mixed with one fixed query.
    internal void Score(in ReadOnlyTensorSpan<double> features, Span<double> destination,
        int? reference, int? query, int? subset, CancellationToken token, PermutationStep? step = null)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            _predict(features, destination);
        }
        catch (OverflowException error)
        {
            // RegressionModel checks its own output buffer. Keep the cause and avoid a second model call.
            CheckScores(destination, reference, query, subset, step, error);
            throw;
        }

        token.ThrowIfCancellationRequested();
        CheckScores(destination, reference, query, subset, step, null);
        Interlocked.Increment(ref _batches);
        Interlocked.Add(ref _evaluations, destination.Length);
        Progress?.CompleteBatch();
    }

    private void CheckScores(ReadOnlySpan<double> scores, int? reference, int? query,
        int? subset, PermutationStep? step, OverflowException? cause)
    {
        for (var row = 0; row < scores.Length; row++)
        {
            var finite = double.IsFinite(scores[row]);
            if (finite && (Output != ShapOutput.Probability || scores[row] is >= 0 and <= 1))
            {
                continue;
            }

            var source = query is null ? $"reference row {reference + row}"
                : reference is null ? $"query row {query + row}"
                : step is { } s ? $"query row {query}, reference row {reference + row}, pair {s.Pair}, " +
                    $"{(s.Reverse ? "reverse" : "forward")} step {s.Step}"
                : $"query row {query}, reference row {reference + row}, subset {subset}";
            var message = finite ? $"Probability outside [0, 1] for {source}." : $"Nonfinite prediction for {source}.";
            if (cause is not null)
            {
                throw new OverflowException(message, cause);
            }

            throw new ArithmeticException(message);
        }
    }
}
