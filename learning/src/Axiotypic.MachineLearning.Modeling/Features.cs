// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Describes transformations of named predictors before fitting them to any rows.</summary>
public static class Features
{
    /// <summary>Fills NaN with the mean of the finite training values. Infinities are errors.</summary>
    public static NumericFeature ImputeMean(this ColumnRef<double> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new(column, standardize: false);
    }

    /// <summary>Creates one indicator per trimmed text level except the reference.</summary>
    /// <param name="column">The result of calling Trim on a string column reference.</param>
    /// <param name="reference">The key whose rows have all indicators zero.</param>
    /// <param name="levels">Keys in coefficient order, including the reference. By default use declared categories,
    /// or learn the distinct keys in first occurrence order from training rows.</param>
    /// <param name="unknownLevel">Optional name for a new, final indicator for unseen keys. Otherwise they fail.</param>
    /// <remarks>Copies and trims the supplied keys. Nulls always fail, even with an unknown indicator.
    /// At fit time the trimmed reference must be a known key. Use at least two levels including any reserved key.</remarks>
    /// <exception cref="ArgumentException">The operation is not a string trim or a key is null.</exception>
    public static Feature Treatment(this ColumnExpression column, string reference, string[]? levels = null,
        string? unknownLevel = null)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(reference);
        var source = column.TrimmedText
            ?? throw new ArgumentException("Call Trim on a string column before Treatment.", nameof(column));
        return new TreatmentFeature(source, reference.Trim(), levels, unknownLevel?.Trim());
    }

    /// <summary>Copies the branches in output order. Each must name a different predictor.</summary>
    /// <exception cref="ArgumentException">The list is empty, a branch is null or a name repeats.</exception>
    public static FeaturePlan Combine(params Feature[] features)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentOutOfRangeException.ThrowIfZero(features.Length);
        foreach (var feature in features)
        {
            ArgumentNullException.ThrowIfNull(feature, nameof(features));
        }

        return new(features);
    }
}
