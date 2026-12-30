// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>A fitted encoder and the ridge coefficients for its columns. Neither keeps the training rows.</summary>
/// <remarks>
/// Pass raw predictor columns to <see cref="Predict(IReadOnlyDataFrame)"/> or <see cref="PredictInto"/>.
/// To inspect the calculation for a row, call <see cref="FittedFeaturePlan.Transform"/> on
/// <see cref="Encoder"/> and match the resulting columns to the slopes of <see cref="Model"/>
/// by position. A single input can account for several slopes when it represents a category.
/// </remarks>
public sealed class FittedFrameRidge : IFramePredictor
{
    internal FittedFrameRidge(FittedFeaturePlan encoder, RidgeRegressionModel model) =>
        (Encoder, Model) = (encoder, model);

    /// <summary>Gets the learned preparation rules and the schema in coefficient order.</summary>
    public FittedFeaturePlan Encoder { get; }

    /// <summary>Gets the original predictor names and types in encoder order. Each predictor appears once,
    /// even if the encoder turns it into several columns. The response and split key are omitted.</summary>
    public IReadOnlyList<PredictorInput> Inputs => Encoder.PredictorInputs;

    /// <summary>Gets the fitted regression. Slope <c>i</c> multiplies column <c>i</c> of the encoded
    /// matrix. The intercept is stored separately.</summary>
    public RidgeRegressionModel Model { get; }

    /// <summary>Gets what the saved model keeps from training. No file includes the rows themselves.</summary>
    /// <remarks>
    /// <see cref="SavedTrainingData.Derived"/> means the file includes derived information such as
    /// sums of products. <see cref="SavedTrainingData.None"/> means it needs only the fitted results.
    /// These can still include means and category names that reveal information about individual rows,
    /// especially in small samples.
    /// </remarks>
    public SavedTrainingData TrainingData => PipelineFormat.TrainingDataOf(Model);

    /// <summary>Writes the preparation rules, design schema and ridge predictor and leaves the stream open.</summary>
    /// <param name="destination">A writable stream positioned where the file should start.</param>
    /// <param name="limits">File size and dimension limits, or null for the defaults.
    /// Count each encoded indicator separately toward the column limit.</param>
    /// <remarks>The writer checks support and limits before writing any bytes. Text comparisons must
    /// be ordinal, with or without case sensitivity. Check <see cref="TrainingData"/> before sharing the file.</remarks>
    /// <example>
    /// Save a predictor, rewind the stream and score two rows with the restored predictor.
    /// The missing duration becomes the training mean of one hour.
    /// <code language="csharp">
    /// using System.IO;
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// ReadOnlyDataFrame train =
    /// [
    ///     ReadOnlySeries.Create([0d, 2], "hours"),
    ///     ReadOnlySeries.Create([2d, 6], "score")
    /// ];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Regressors.Ridge(penalty: 2));
    /// var fitted = plan.Fit(train, Col.Named&lt;double&gt;("score"));
    ///
    /// using var stream = new MemoryStream();
    /// fitted.Save(stream);
    /// stream.Position = 0;
    /// var restored = FittedFrameRidge.Load(stream);
    /// ReadOnlyDataFrame visits = [ReadOnlySeries.Create([double.NaN, 3d], "hours")];
    /// double[] scores = new double[2];
    /// restored.PredictInto(visits, scores); // [4, 6]
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="NotSupportedException">A step, name or comparer cannot be saved, encoded column
    /// names repeat or a limit is exceeded.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        FramePredictorFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one fitted predictor from the current position to the end and leaves the stream open.</summary>
    /// <param name="source">A readable stream positioned at the first byte of the saved predictor.</param>
    /// <param name="limits">File size and dimension limits, or null for the defaults.</param>
    /// <returns>A predictor that can score new frames without the original plan or training rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="FormatException">The file is invalid, has trailing data, uses an unsupported version
    /// or exceeds a limit.</exception>
    public static FittedFrameRidge Load(Stream source, SavedFileLimits? limits = null) =>
        FramePredictorFormat.LoadRidge(source, limits ?? SavedFileLimits.Default);

    /// <summary>Applies the fitted encoder and predicts the response for each row independently.</summary>
    /// <param name="data">A frame with the original predictor names and types in any order.
    /// The target and split key are unnecessary.</param>
    /// <returns>One prediction per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="FormatException">An exact solve finds inconsistent sums in a loaded model.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public double[] Predict(IReadOnlyDataFrame data) => Predict(data, null);

    /// <summary>Writes one prediction per row in input order after all predictions succeed.</summary>
    /// <param name="data">A frame with the original predictor names and types in any order. It may have zero rows.</param>
    /// <param name="destination">Exactly one element per row, separate from the numeric predictor columns.</param>
    /// <remarks>Use this method to fill an existing output buffer. It still allocates temporary storage
    /// for the encoded rows and predictions. If any row fails, the entire destination stays unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The data cannot be encoded, the destination length is wrong
    /// or the destination overlaps an input predictor.</exception>
    /// <exception cref="FormatException">An exact solve finds inconsistent sums in a loaded model.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(data);
        var frame = new FrameColumnIndex(data);
        if (frame.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Predict(frame, null, destination).CopyTo(destination);
    }

    internal double[] Predict(IReadOnlyDataFrame data, int[]? sourceRows)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Predict(new FrameColumnIndex(data), sourceRows, default);
    }

    private double[] Predict(FrameColumnIndex frame, int[]? sourceRows, ReadOnlySpan<double> destination)
    {
        var (matrix, predictions) = Encoder.Encode(frame, sourceRows, destination);
        return Predict(matrix, predictions, sourceRows);
    }

    internal double[] Predict(DesignMatrix matrix, double[] predictions, int[]? sourceRows)
    {
        try
        {
            Model.PredictInto(matrix.AsTensorSpan(), predictions);
        }
        catch (OverflowException error)
        {
            // The model checks the output as a whole. Locate an offending row only on failure.
            var row = Array.FindIndex(predictions, static value => !double.IsFinite(value));
            if (row < 0)
            {
                throw;
            }

            throw new OverflowException($"Prediction at row {sourceRows?[row] ?? row} is outside the finite double range.", error);
        }

        return predictions;
    }
}
