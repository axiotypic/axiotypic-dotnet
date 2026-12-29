// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>A fitted encoder and the ridge coefficients for its columns. Neither keeps the training rows.</summary>
public sealed class FittedFrameRidge : IFramePredictor
{
    internal FittedFrameRidge(FittedFeaturePlan encoder, RidgeRegressionModel model) =>
        (Encoder, Model) = (encoder, model);

    /// <summary>Gets the learned preparation rules and the schema in coefficient order.</summary>
    public FittedFeaturePlan Encoder { get; }

    /// <summary>Gets the columns that a prediction reads, in the order of the encoder. Each is a predictor.</summary>
    public IReadOnlyList<PredictorInput> Inputs => field ??= [.. Encoder.Features.Select(feature =>
        new PredictorInput(feature.Source.Name, feature.Source.ItemType, PredictorInputRoles.Predictor))];

    /// <summary>Gets the regression on the encoded columns, including the intercept.</summary>
    public RidgeRegressionModel Model { get; }

    /// <summary>Gets what the saved model keeps from training. No file includes the rows themselves.</summary>
    /// <remarks>Ridge normally keeps derived sums or exact results. These and category keys can reveal
    /// information about the training observations, especially in small samples.</remarks>
    public SavedTrainingData TrainingData => PipelineFormat.TrainingDataOf(Model);

    /// <summary>Writes the fitted preparation rules, design schema and ridge predictor. Leaves the stream open.</summary>
    /// <remarks>Only ordinal and ordinal ignore-case text comparisons have a saved form. The default limits
    /// apply unless supplied. The writer checks support and limits before writing to the stream.</remarks>
    /// <exception cref="NotSupportedException">A step, name or comparer cannot be saved or a limit is exceeded.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        FrameRidgeFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads a fitted predictor from the current position to the end. Leaves the stream open.</summary>
    /// <remarks>The default limits apply unless supplied. Predict from the named predictors alone.
    /// Loading requires neither the training data nor the original plan.</remarks>
    /// <exception cref="FormatException">The file is invalid, unsupported or exceeds a limit.</exception>
    public static FittedFrameRidge Load(Stream source, SavedFileLimits? limits = null) =>
        FrameRidgeFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Predicts in input order. A frame with the required predictors and no rows gives an empty array.</summary>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="FormatException">An exact solve finds inconsistent sums in a loaded model.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public double[] Predict(IReadOnlyDataFrame data) => Predict(data, null);

    /// <summary>Writes one prediction per row after all predictions succeed.</summary>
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
