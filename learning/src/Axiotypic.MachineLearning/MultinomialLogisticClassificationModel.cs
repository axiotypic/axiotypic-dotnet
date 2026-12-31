// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted multinomial logistic regression on the feature scale supplied to the classifier.</summary>
/// <remarks>
/// The score of a class is its intercept plus the sum of its slopes times the features. The probabilities of a row are
/// proportional to the exponentials of its scores. The model owns its state, so several threads can predict at once. It
/// keeps no training rows.
/// </remarks>
public sealed class MultinomialLogisticClassificationModel : MulticlassClassificationModel
{
    // The score of a class is its element here plus Σ (xⱼ − cⱼ) wⱼ. With centers cⱼ near the means, this keeps the digits
    // that Intercept + Σ xⱼ wⱼ would lose if a column varies little around a large value, such as a year.
    private readonly double[] _centerScores;
    private readonly double[] _centers;
    private readonly double[] _slopes;
    private readonly double[] _intercepts;

    // Takes over the arrays, so the caller must not change them later. The slopes of the first class come first.
    internal MultinomialLogisticClassificationModel(ClassLabels classes, double[] centerScores, double[] centers,
        double[] slopes, double penalty, int iterations, double errorBound) : base(centers.Length, classes)
    {
        _centerScores = centerScores;
        _centers = centers;
        _slopes = slopes;
        _intercepts = new double[classes.Count];
        var origin = new double[centers.Length];
        for (var k = 0; k < _intercepts.Length; k++)
        {
            _intercepts[k] = ExactScore(origin, k).GetSum();
        }

        Penalty = penalty;
        Iterations = iterations;
        ErrorBound = errorBound;
    }

    /// <summary>Score of each class when all input features are zero, in class order. They add up to zero apart from
    /// rounding.</summary>
    public ReadOnlySpan<double> Intercepts => _intercepts;

    /// <summary>Slopes with one row per class and one column per feature, on the transformed scale when fitted after a
    /// transform.</summary>
    /// <remarks>
    /// Each column adds up to zero apart from rounding. Holding other features fixed, increasing a feature by one
    /// multiplies the odds of class A against class B by <c>exp(a − b)</c>, where a and b are their slopes for the
    /// feature. A single slope says little, because a class can have a positive one and still become less likely.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Slopes => new(_slopes, [Classes.Count, FeatureCount]);

    /// <summary>Multiplier used for half the sum of squared slopes.</summary>
    public double Penalty { get; }

    /// <summary>Number of iterations that the fit took.</summary>
    public int Iterations { get; }

    /// <summary>Upper bound on how far the probabilities of the training rows are from those of the exact fit.</summary>
    /// <remarks>
    /// Compare this model's probabilities for a training row with those of the exact fit, and take half the sum of the
    /// absolute differences. No single probability of the row differs by more. The root mean square of this number over
    /// the training rows is at most the bound. The bound comes from the gradient of the loss. It excludes rounding error
    /// in that gradient or in a prediction.
    /// </remarks>
    public double ErrorBound { get; }

    /// <summary>Gets what a saved file of this model keeps from the training rows.</summary>
    /// <remarks>It is always <see cref="SavedTrainingData.None"/>. That does not make a file anonymous, because the slopes
    /// and the column means come from the rows. A slope can describe one row if only that row has a value in the
    /// column.</remarks>
    public SavedTrainingData TrainingData => MulticlassClassifierFormat.TrainingDataOf(this);

    // The constructor makes the same model from these values.
    internal (double[] CenterScores, double[] Centers, double[] Slopes) State => (_centerScores, _centers, _slopes);

    /// <summary>Reads one saved model to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new model has the same classes in the same order, and predicts from exactly the same numbers as the
    /// original. The last digits of a probability can still depend on the processor, the version of .NET and the other rows
    /// in the call, as they do without a file. The model cannot continue training. Use
    /// <see cref="Pipeline.LoadMulticlassClassifier{TModel}"/> for a model that was saved with its pipeline.</remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or
    /// holds a pipeline.</exception>
    public static MultinomialLogisticClassificationModel Load(Stream source, SavedFileLimits? limits = null) =>
        MulticlassClassifierFormat.LoadModel(source, limits ?? SavedFileLimits.Default);

    /// <summary>Writes this model to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>Other threads can predict meanwhile.</remarks>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">A label is not valid Unicode, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        MulticlassClassifierFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        double[]? buffer = null;
        for (var row = 0; !destination.IsEmpty; row++)
        {
            Predict(DenseData.ReadRow(features, row, ref buffer), destination[..Classes.Count]);
            destination = destination[Classes.Count..];
        }
    }

    private void Predict(ReadOnlySpan<double> values, Span<double> probabilities)
    {
        var (largest, second, size) = (double.NegativeInfinity, double.NegativeInfinity, 0.0);
        for (var k = 0; k < probabilities.Length; k++)
        {
            var score = CenteredSums.Compute(values, _centers, SlopesOf(k), out var magnitude) + _centerScores[k];
            size = Math.Max(size, magnitude + Math.Abs(_centerScores[k]));
            probabilities[k] = score;
            (largest, second) = score > largest ? (score, largest) : (largest, Math.Max(second, score));
        }

        // Only the differences between scores matter. Work them out exactly if a score is not finite, or if the gap
        // between the two largest has lost about half its digits.
        if (!double.IsFinite(size) || (size > 0 && largest - second <= size * (1.0 / (1 << 26))))
        {
            WriteExactDifferences(values, probabilities);
        }

        Softmax.ToProbabilities(probabilities);
    }

    // Writes how far each score is below the largest one. Rounds once, at the end. This is far slower than an ordinary sum.
    private void WriteExactDifferences(ReadOnlySpan<double> values, Span<double> differences)
    {
        var scores = new ExactProductSum[differences.Length];
        var largest = 0;
        for (var k = 0; k < scores.Length; k++)
        {
            scores[k] = ExactScore(values, k);
            if (Subtract(scores[k], scores[largest]).Sign > 0)
            {
                largest = k;
            }
        }

        for (var k = 0; k < scores.Length; k++)
        {
            differences[k] = Subtract(scores[k], scores[largest]).GetSum();
        }
    }

    private static ExactProductSum Subtract(ExactProductSum left, ExactProductSum right)
    {
        right.Multiply(-1);
        left.Add(right);
        return left;
    }

    private ExactProductSum ExactScore(ReadOnlySpan<double> values, int position)
    {
        var slopes = SlopesOf(position);
        var sum = new ExactProductSum();
        sum.AddProduct(_centerScores[position], 1);
        for (var j = 0; j < slopes.Length; j++)
        {
            sum.AddProduct(values[j], slopes[j]);
            sum.AddProduct(-_centers[j], slopes[j]);
        }

        return sum;
    }

    private ReadOnlySpan<double> SlopesOf(int position) => _slopes.AsSpan(position * FeatureCount, FeatureCount);
}
