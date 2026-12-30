// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A fitted model that gives one number for each row of a data frame.</summary>
/// <remarks>
/// A model finds its columns by name, so their order does not matter and the frame can have others. The number is on the scale
/// that the model documents.
/// </remarks>
public interface IFramePredictor
{
    /// <summary>Gets the columns that the model reads, each once.</summary>
    /// <remarks>Use <see cref="FrameSchema.Create"/> to check a frame against them.</remarks>
    IReadOnlyList<PredictorInput> Inputs { get; }

    /// <summary>Predicts each row, in the order of the frame. A frame with the columns and no rows gives an empty array.</summary>
    /// <param name="data">The frame.</param>
    /// <exception cref="ArgumentException">A column is missing, appears twice, has the wrong type or holds a value that the
    /// model cannot use.</exception>
    /// <exception cref="OverflowException">A prediction is outside the range of a double.</exception>
    double[] Predict(IReadOnlyDataFrame data);

    /// <summary>Writes the numbers that <see cref="Predict"/> gives, or nothing if a row fails.</summary>
    /// <param name="data">The frame.</param>
    /// <param name="destination">One element for each row.</param>
    /// <exception cref="ArgumentException">The destination has the wrong length, or <see cref="Predict"/> would refuse the
    /// frame.</exception>
    /// <exception cref="OverflowException">A prediction is outside the range of a double.</exception>
    void PredictInto(IReadOnlyDataFrame data, Span<double> destination);
}
