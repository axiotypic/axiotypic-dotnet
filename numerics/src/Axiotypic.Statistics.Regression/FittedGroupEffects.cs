// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Estimated Gaussian deviations for one varying block.</summary>
/// <remarks>
/// For a varying intercept, <see cref="Covariance"/> describes how much the intercepts vary across
/// groups. <see cref="Modes"/> gives the estimated departure of each group from the common intercept.
/// Neither quantity is a standard error of a population coefficient.
/// </remarks>
public sealed class FittedGroupEffects
{
    private readonly VaryingBlock? _block;

    internal FittedGroupEffects(VaryingBlock block, double[] covariance, double[] modes, bool singular)
        : this(new VaryingSchema(block.Groups, block.Design.Schema, block.Covariance), covariance, modes, singular)
        => _block = block;

    internal FittedGroupEffects(VaryingSchema block, ReadOnlyMemory<double> covariance, ReadOnlyMemory<double> modes, bool singular)
        => (Groups, Schema, Structure, CovarianceMemory, ModeMemory, IsSingular) =
            (block.Groups, block.Design, block.Covariance, covariance, modes, singular);

    internal ReadOnlyMemory<double> CovarianceMemory { get; }
    internal ReadOnlyMemory<double> ModeMemory { get; }

    /// <summary>Gets the training design, group lookup and covariance structure.</summary>
    /// <exception cref="InvalidOperationException"><see cref="MixedModelFit.HasTrainingRows"/> is false for the fit.</exception>
    public VaryingBlock Block => _block ?? throw FitSummary.TrainingDataRequired();
    /// <summary>Gets the encoding of the local columns. Use it to transform new rows for <see cref="ForRows"/>.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the fitted group levels. Map the keys of new rows with <see cref="GroupIndex{T}.Map"/>.</summary>
    /// <remarks>After the fit is loaded from a file, this has the levels but no training rows.</remarks>
    public GroupIndex Groups { get; }
    /// <summary>Gets the covariance structure that the fit used.</summary>
    public Covariance Structure { get; }
    /// <summary>Gets the estimated group covariance in local column order on the linear predictor scale.</summary>
    /// <remarks>
    /// The diagonal entries are variances across groups. Off-diagonal entries describe how deviations such
    /// as a group's intercept and slope vary together.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Covariance => new(CovarianceMemory.Span, [Schema.ColumnCount, Schema.ColumnCount]);
    /// <summary>Gets deviations indexed by fitted group and local column. Unobserved levels have zero mode.</summary>
    public ReadOnlyTensorSpan<double> Modes => new(ModeMemory.Span, [Groups.Count, Schema.ColumnCount]);
    /// <summary>Whether a fitted factor diagonal is near zero after scaling by the local column magnitude.</summary>
    /// <remarks>For an unstructured covariance, the factor and the magnitude are those of orthonormal local columns.</remarks>
    public bool IsSingular { get; }

    /// <summary>Maps the fitted group modes to a new local design using the original key lookup.</summary>
    /// <param name="design">Local predictors transformed with this block's schema.</param>
    /// <param name="groups">One group per row, mapped with the fitted lookup.</param>
    /// <exception cref="ArgumentException">The local schema, group levels or rows are incompatible.</exception>
    public GroupPredictionRows ForRows(DesignMatrix design, GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(groups);
        if (design.Schema != Schema || groups.RowCount != design.RowCount || !Groups.SharesLevels(groups))
        {
            throw new ArgumentException("Use the fitted local schema and one mapped group per prediction row.");
        }

        groups.ValidateRows(design);
        return new(this, design, groups);
    }
}
