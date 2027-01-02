// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Limits and optional progress for one explanation. All three limits must be positive.</summary>
/// <remarks>
/// <see cref="Shap"/> checks the planned work before scoring any rows. A nonpositive limit raises
/// <see cref="ArgumentOutOfRangeException"/>. A request beyond the evaluation or storage budget raises
/// <see cref="NotSupportedException"/>. The method never switches to sampling on its own.
/// </remarks>
public sealed record ShapLimits
{
    /// <summary>Maximum number of rows in one prediction call. The default is 256.</summary>
    /// <remarks>Smaller batches can save buffer space at the cost of more calls to the predictor.
    /// For example, at most two rows per batch means that scoring five reference rows takes three calls.
    /// The last call scores just one row. See <see cref="ShapResult.BatchCount"/>.</remarks>
    public int MaxBatchRows { get; init; } = 256;

    /// <summary>Maximum number of rows scored across all calls. The default is ten million.</summary>
    /// <remarks>
    /// For b reference rows, n queries and p inputs after grouping, the linear methods score b + n rows.
    /// Enumeration adds <c>n × b × (2^p - 2)</c> mixed rows. Sampling k pairs per query instead adds
    /// <c>2 × k × n × b × (p - 1)</c>. The count is independent of <see cref="MaxBatchRows"/>.
    /// For four reference rows, one query and two inputs, enumeration needs 4 + 1 + 8 = 13 scores.
    /// Sampling one pair costs the same here because it covers both possible orders. Extra pairs
    /// repeat work. See <see cref="ShapResult.EvaluationCount"/>.
    /// </remarks>
    public long MaxEvaluations { get; init; } = 10_000_000;

    /// <summary>Maximum bytes of array data for the result and working buffers. The default is 64 MiB.</summary>
    /// <remarks>
    /// Sampling reserves separate buffers for each worker, up to the smaller of the pair count and
    /// the worker limit. With one input there are no mixed rows and no worker buffers for them.
    /// Reducing the worker limit or batch size can save memory. The budget excludes object headers,
    /// the caller's data and memory used by the model itself.
    /// </remarks>
    public long MaxBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Optional monitor for the prediction batches and pairs of orders in one call.</summary>
    /// <remarks>
    /// The methods of <see cref="Shap"/> and of <c>PosteriorShap</c> in Axiotypic.MachineLearning.Bayesian report
    /// progress. <c>FormulaShap</c> in Axiotypic.MachineLearning.Modeling takes these limits but does not use the monitor.
    /// Leave null to reuse the limits without tracking progress. Once a call starts reporting totals, reusing
    /// the monitor raises <see cref="InvalidOperationException"/>. A record copy shares the monitor unless you
    /// replace it, for example <c>limits with { Progress = new ShapProgress() }</c>.
    /// </remarks>
    public ShapProgress? Progress { get; init; }

    internal void CheckPositive(string parameter)
    {
        if (MaxBatchRows < 1 || MaxEvaluations < 1 || MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(parameter, "All limits must be positive.");
        }
    }
}
