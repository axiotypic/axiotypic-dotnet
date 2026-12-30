// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>What a fit cannot decide, or does not know, when it becomes a <see cref="RegressionPredictor"/>.</summary>
/// <remarks>
/// A fit in memory knows the name and type of each column, and so does a Bayesian model. A least-squares or maximum-likelihood
/// fit from a file knows only those of its predictors and groups, so give <see cref="OffsetColumn"/> if the model has an offset.
/// </remarks>
public sealed class PredictorOptions
{
    /// <summary>Gets whether a fit without groups also gives the uncertainty of its coefficients. The default is true.</summary>
    /// <remarks>
    /// Predictions do not need it, but intervals do. Its size grows with the square of the number of columns. A mixed fit never
    /// gives it, because it does not cover the uncertainty of the group effects. A posterior has draws in its place.
    /// </remarks>
    public bool IncludeCovariance { get; init; } = true;

    /// <summary>Gets whether each number of a posterior takes 8 bytes instead of 4. The default is false.</summary>
    /// <remarks>
    /// Four bytes keep about seven digits, which is far more than the draws of a sampler agree on. They can be too few if a
    /// predictor has a large center and a small spread, such as a year. The export then fails, and you can center the predictor
    /// or set this. Any other fit always uses 8 bytes.
    /// </remarks>
    public bool UseDoublePrecision { get; init; }

    /// <summary>Gets the name of the response, or null for the name in the fit.</summary>
    public string? ResponseName { get; init; }

    /// <summary>Gets the column with the offsets or exposures of new rows, or null for the column of the fit.</summary>
    /// <remarks>It holds the same kind of number as in training. For a model with exposures, these are not logs.</remarks>
    public ColumnRef? OffsetColumn { get; init; }

    /// <summary>Gets the column with the number of binomial trials of new rows, or null for the column of the fit.</summary>
    /// <remarks>Only <see cref="PredictionScale.ExpectedSuccesses"/> needs it. A fit with one common number of trials has no
    /// such column.</remarks>
    public ColumnRef? TrialsColumn { get; init; }

    /// <summary>Gets facts to store with the predictor, or null for none.</summary>
    public PredictorLabel? Label { get; init; }
}
