// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>A fitted encoder and a logistic classifier for several declared classes of named columns.</summary>
/// <remarks>
/// <para>
/// The fitted rules determine how to fill missing values, scale numbers and handle unseen categories. Supply the original
/// predictors in any order. The target and split key are unnecessary.
/// </para>
/// <para>
/// Each row has one probability per class, in the order of <see cref="Classes"/>. <see cref="PredictLabels"/> gives the
/// class with the largest one. In an exact tie, the class declared first wins.
/// </para>
/// <para>
/// This type is not an <see cref="IFramePredictor"/>, because that gives a single number for each row.
/// </para>
/// </remarks>
public sealed class FittedFrameMultinomialLogistic
{
    internal FittedFrameMultinomialLogistic(FittedFeaturePlan encoder, MultinomialLogisticClassificationModel model) =>
        (Encoder, Model) = (encoder, model);

    /// <summary>Gets the learned preparation rules and schema in coefficient order.</summary>
    public FittedFeaturePlan Encoder { get; }

    /// <summary>Gets the required columns in encoder order, each with the predictor role.</summary>
    public IReadOnlyList<PredictorInput> Inputs => Encoder.PredictorInputs;

    /// <summary>Gets the classifier for the encoded columns, including the intercepts and slopes of each class.</summary>
    public MultinomialLogisticClassificationModel Model { get; }

    /// <summary>Gets the classes in the order of the probability columns.</summary>
    public ClassLabels Classes => Model.Classes;

    /// <summary>Gets what the file keeps from training. It contains fitted results only.</summary>
    /// <remarks>The file omits the rows and the name of the target. The classes and category keys can still identify
    /// people.</remarks>
    public SavedTrainingData TrainingData => Model.TrainingData;

    /// <summary>Writes the fitted encoder, the classes in order and the classifier, and leaves the stream open.</summary>
    /// <param name="destination">A writable stream positioned where the file should start.</param>
    /// <param name="limits">File size and dimension limits, or null for the defaults.
    /// Each indicator counts as a separate encoded column.</param>
    /// <remarks>The writer checks support and limits before writing. Text comparisons must be ordinal,
    /// with or without case sensitivity. Check <see cref="TrainingData"/> before sharing the file.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="NotSupportedException">A class, name or comparer cannot be saved, encoded column
    /// names repeat or a limit is exceeded.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        FramePredictorFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads a fitted classifier from the current position to the end and leaves the stream open.</summary>
    /// <param name="source">A readable stream positioned at the first byte of the saved classifier.</param>
    /// <param name="limits">File size and dimension limits, or null for the defaults.</param>
    /// <returns>A classifier with the same classes, in the same order. It takes the original predictors in any order,
    /// without a target column.</returns>
    /// <remarks>The loaded classifier predicts from exactly the same numbers. The last digits of a probability can still
    /// depend on the processor, the version of .NET and the other rows in the call.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="FormatException">The file is invalid, is for another model, has trailing data,
    /// uses an unsupported version or exceeds a limit.</exception>
    public static FittedFrameMultinomialLogistic Load(Stream source, SavedFileLimits? limits = null) =>
        FramePredictorFormat.LoadMultinomialLogistic(source, limits ?? SavedFileLimits.Default);

    /// <summary>Predicts the probability of every class for each row.</summary>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One row per row of the frame, in its order, and one column per class, in the order of
    /// <see cref="Classes"/>. A compatible frame with no rows gives a matrix with no rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or a matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public Tensor<double> PredictProbabilities(IReadOnlyDataFrame data)
    {
        var frame = Index(data);
        return Tensor.Create(Predict(frame, null, default), [frame.RowCount, Classes.Count]);
    }

    /// <summary>Writes the probability of every class for each row, after all predictions succeed.</summary>
    /// <remarks>The method prepares and scores the whole frame in temporary storage before it copies the results. A failed
    /// prediction leaves the destination unchanged.</remarks>
    /// <param name="data">A frame with the original predictors in any order. It may have zero rows.</param>
    /// <param name="destination">One element per row and class, separate from the numeric predictors. The probabilities of
    /// the first row come first, in the order of <see cref="Classes"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The data cannot be encoded, the destination length is wrong
    /// or the destination overlaps a predictor.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public void PredictProbabilitiesInto(IReadOnlyDataFrame data, Span<double> destination)
    {
        var frame = Index(data);
        if ((long)frame.RowCount * Classes.Count != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row and class.", nameof(destination));
        }

        Predict(frame, null, destination).CopyTo(destination);
    }

    /// <summary>Predicts the class with the largest probability for each row.</summary>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One declared label per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public string[] PredictLabels(IReadOnlyDataFrame data) =>
        Model.PredictLabelsSpan(Encoder.Encode(Index(data), null, default).Matrix.AsTensorSpan());

    internal double[] PredictProbabilities(IReadOnlyDataFrame data, int[] sourceRows) =>
        Predict(Index(data), sourceRows, default);

    internal double[] PredictProbabilities(DesignMatrix matrix)
    {
        var probabilities = new double[matrix.RowCount * Classes.Count];
        Model.PredictProbabilitiesInto(matrix.AsTensorSpan(), probabilities);
        return probabilities;
    }

    private static FrameColumnIndex Index(IReadOnlyDataFrame data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new(data, nameof(data));
    }

    private double[] Predict(FrameColumnIndex data, int[]? sourceRows, ReadOnlySpan<double> destination) =>
        (long)data.RowCount * Classes.Count > Array.MaxLength
            ? throw new ArgumentException("The matrix of probabilities is too large. Predict fewer rows at a time.",
                nameof(data))
            : PredictProbabilities(Encoder.Encode(data, sourceRows, destination).Matrix);
}
