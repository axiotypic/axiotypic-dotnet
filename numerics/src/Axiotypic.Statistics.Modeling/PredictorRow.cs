// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>One row as the numbers that the coefficients multiply. A caller can fill it again for the next row.</summary>
internal sealed class PredictorRow(ModelSchema schema)
{
    /// <summary>Gets the population columns.</summary>
    public double[] Population { get; } = new double[schema.Population!.ColumnCount];

    /// <summary>Gets the columns of each varying block.</summary>
    public double[][] Blocks { get; } = [.. schema.Varying.Select(block => new double[block.Design.ColumnCount])];

    /// <summary>Gets the position of the group of the row in each varying block.</summary>
    public int[] Groups { get; } = new int[schema.Varying.Count];

    /// <summary>Gets or sets the offset, or null for none. An exposure is already a log.</summary>
    public double? Offset { get; set; }

    /// <summary>Gets whether any number is missing.</summary>
    public bool HasMissing => Population.Contains(double.NaN) || Offset is double.NaN ||
        Array.Exists(Blocks, block => block.Contains(double.NaN));
}
