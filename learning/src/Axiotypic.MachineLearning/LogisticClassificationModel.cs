// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted logistic regression on the feature scale supplied to the classifier.</summary>
/// <remarks>It owns its state, so several threads can predict at once. It keeps no training rows.</remarks>
public sealed class LogisticClassificationModel : BinaryClassificationModel, ISparseBinaryClassificationModel, ISaveWithLabelRule
{
    // The log odds of a row are _centerLogOdds + Σ (xⱼ − cⱼ) wⱼ. With centers cⱼ near the means, this keeps the digits
    // that Intercept + Σ xⱼ wⱼ would lose if a column varies little around a large value, such as a year.
    private readonly double _centerLogOdds;
    private readonly double[] _centers;
    private readonly double[] _slopes;

    // What the intercept loses when it is rounded to a double.
    private readonly double _interceptRemainder;

    // Takes over both arrays, so the caller must not change them later.
    internal LogisticClassificationModel(double centerLogOdds, double[] centers, double[] slopes, LabelRule labelRule,
        double penalty, int iterations, double errorBound) : base(slopes.Length, labelRule)
    {
        _centerLogOdds = centerLogOdds;
        _centers = centers;
        _slopes = slopes;
        var sum = CenteredSum();
        Intercept = sum.GetSum();

        // An exact sum takes finite numbers only. Infinity would shift its integer by about 2³¹ bits. No fit gives an infinite
        // intercept, and the reader of saved files refuses one.
        if (double.IsFinite(Intercept))
        {
            sum.AddProduct(Intercept, -1);
            _interceptRemainder = sum.GetSum();
        }

        Penalty = penalty;
        Iterations = iterations;
        ErrorBound = errorBound;
    }

    /// <summary>Log odds of the positive label when all input features are zero.</summary>
    public double Intercept { get; }

    /// <summary>Slopes in input column order, on the transformed scale when fitted after a transform.</summary>
    /// <remarks>Holding other features fixed, increasing a feature by one adds its slope to the log odds. For example,
    /// a slope of ln(2) doubles the odds. Odds of 1 to 1 become 2 to 1, so probability rises from 1/2 to 2/3.</remarks>
    public ReadOnlySpan<double> Slopes => _slopes;

    /// <summary>Multiplier used for half the sum of squared slopes.</summary>
    public double Penalty { get; }

    /// <summary>Number of iterations that the fit took.</summary>
    public int Iterations { get; }

    /// <summary>Upper bound on how far the probabilities of the training rows are from those of the exact fit.</summary>
    /// <remarks>
    /// Take the differences between this model's probabilities for the training rows and those of the exact fit. Their
    /// root mean square, weighted by the training weights if supplied, is at most this bound. The bound comes from
    /// the gradient of the loss. It excludes rounding error in that gradient or in a prediction.
    /// </remarks>
    public double ErrorBound { get; }

    /// <summary>Gets what a saved file of this model keeps from the training rows.</summary>
    /// <remarks>It is always <see cref="SavedTrainingData.None"/>. That does not make a file anonymous, because the slopes
    /// and the column means come from the rows. A slope can describe one row if only that row has a value in the
    /// column.</remarks>
    public SavedTrainingData TrainingData => BinaryClassifierFormat.TrainingDataOf(this);

    // The constructor makes the same model from these values.
    internal (double CenterLogOdds, double[] Centers, double[] Slopes) State => (_centerLogOdds, _centers, _slopes);

    /// <summary>Reads one saved model to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new model predicts from exactly the same numbers as the original and has the same decision rule. The last
    /// digits of a probability can still depend on the processor, the version of .NET and the other rows in the call,
    /// as they do without a file. A probability at the threshold can then get the other label.
    /// <para>The new model cannot continue training. Use <see cref="Pipeline.LoadClassifier{TModel}"/> or
    /// <see cref="SparsePipeline.LoadClassifier{TModel}"/> for a model that was saved with its pipeline.</para>
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or
    /// holds a pipeline.</exception>
    public static LogisticClassificationModel Load(Stream source, SavedFileLimits? limits = null) =>
        BinaryClassifierFormat.LoadLogistic(source, limits ?? SavedFileLimits.Default);

    /// <summary>Writes this model to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>Other threads can predict meanwhile.</remarks>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BinaryClassifierFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    void ISaveWithLabelRule.Save(Stream destination, SavedFileLimits limits, LabelRule rule) =>
        BinaryClassifierFormat.Save(destination, this, limits, rule);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictLogOdds(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        var output = new double[features.RowCount];
        PredictChecked(features, output);
        return output;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        SparseData.CheckFeatures(features, FeatureCount);
        PredictChecked(features, destination);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictProbabilities(SparseMatrix<double> features)
    {
        var output = PredictLogOdds(features);
        LogOdds.ToProbabilities(output);
        return output;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination)
    {
        PredictLogOddsInto(features, destination);
        LogOdds.ToProbabilities(destination);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    public double[] PredictLabels(SparseMatrix<double> features)
    {
        var output = PredictProbabilities(features);
        LabelRule.Apply(output);
        return output;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination)
    {
        PredictProbabilitiesInto(features, destination);
        LabelRule.Apply(destination);
    }

    /// <inheritdoc/>
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        double[]? buffer = null;
        for (var row = 0; row < destination.Length; row++)
        {
            destination[row] = PredictDense(DenseData.ReadRow(features, row, ref buffer));
        }
    }

    private double PredictDense(ReadOnlySpan<double> values)
    {
        // Track the size of the terms in the same pass as the dot product, without a centered row buffer.
        var sum = 0.0;
        var magnitude = 0.0;
        var j = 0;
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<double>.Count)
        {
            Vector<double> sums = default, magnitudes = default;
            for (; j <= values.Length - Vector<double>.Count; j += Vector<double>.Count)
            {
                var centered = new Vector<double>(values[j..]) - new Vector<double>(_centers, j);
                var terms = centered * new Vector<double>(_slopes, j);
                sums += terms;
                magnitudes += Vector.Abs(terms);
            }

            sum = Vector.Sum(sums);
            magnitude = Vector.Sum(magnitudes);
        }

        for (; j < values.Length; j++)
        {
            var term = (values[j] - _centers[j]) * _slopes[j];
            sum += term;
            magnitude += Math.Abs(term);
        }

        // As in ScaledLinearSolution, retry when cancellation costs about half the significand. Start from
        // the original values because subtracting the centers can itself have lost the decisive digits.
        sum += _centerLogOdds;
        magnitude += Math.Abs(_centerLogOdds);
        return !double.IsFinite(sum) || (magnitude > 0 && Math.Abs(sum) <= magnitude * (1.0 / (1 << 26)))
            ? PredictExactly(values) : sum;
    }

    // Rounds once, at the end. This is far slower than an ordinary sum.
    private double PredictExactly(ReadOnlySpan<double> values)
    {
        var sum = CenteredSum();
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(values[j], _slopes[j]);
        }

        return sum.GetSum();
    }

    // The log odds for a row of zeros.
    private ExactProductSum CenteredSum()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(_centerLogOdds, 1);
        for (var j = 0; j < _slopes.Length; j++)
        {
            sum.AddProduct(-_centers[j], _slopes[j]);
        }

        return sum;
    }

    // Subtracting the centers would fill in the zeros, so this starts from the intercept. If a column varies little around a
    // large value, its product nearly cancels the intercept. The sum therefore also adds up what each step loses to
    // rounding, as in algorithm Dot2 of Ogita, Rump and Oishi (https://doi.org/10.1137/030601818).
    private void PredictChecked(SparseMatrix<double> features, Span<double> destination)
    {
        for (var row = 0; row < destination.Length; row++)
        {
            var columns = features.RowColumns(row);
            var values = features.RowValues(row)[..columns.Length];
            var (sum, lost) = (Intercept, _interceptRemainder);
            for (var k = 0; k < columns.Length; k++)
            {
                var slope = _slopes[columns[k]];
                var product = values[k] * slope;
                lost += Math.FusedMultiplyAdd(values[k], slope, -product);
                var next = sum + product;
                var back = next - sum;
                lost += sum - (next - back) + (product - back);
                sum = next;
            }

            destination[row] = double.IsFinite(sum + lost) ? sum + lost : PredictExactly(columns, values);
        }
    }

    private double PredictExactly(ReadOnlySpan<int> columns, ReadOnlySpan<double> values)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(Intercept, 1);
        sum.AddProduct(_interceptRemainder, 1);
        for (var k = 0; k < columns.Length; k++)
        {
            sum.AddProduct(values[k], _slopes[columns[k]]);
        }

        return sum.GetSum();
    }
}
