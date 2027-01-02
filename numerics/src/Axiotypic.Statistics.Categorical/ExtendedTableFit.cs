// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A fit in which the margins of the data force some possible cells to zero.</summary>
/// <remarks>
/// <para>
/// The fit leaves out the forced zeros and fits the same model to the other cells. No finite coefficients give this table, but
/// they can come as close to it as you like, and its likelihood is the limit that they approach.
/// </para>
/// <para>
/// There are two counts of degrees of freedom and no p-value. <see cref="NominalDegreesOfFreedom"/> includes the forced zeros
/// and <see cref="FaceDegreesOfFreedom"/> does not. The usual chi-squared reference assumes a large expected count in every
/// cell, and cells that were chosen before the data. Neither is true here.
/// </para>
/// <para>
/// A cell with a fitted count of zero can be impossible, forced to zero, or in a profile whose fixed total is zero.
/// <see cref="Spec"/> has the first kind, <see cref="Support"/> the second and the sampling plan the third.
/// </para>
/// </remarks>
public sealed class ExtendedTableFit
{
    // Tests and criteria accept a TableFit. Keep it here, so that they cannot use the face as if it were the whole table.
    private readonly TableFit _face;

    internal ExtendedTableFit(TableBasis nominal, SupportResult.Found support, TableFit face) =>
        (NominalBasis, Support, _face) = (nominal, support, face);

    internal TableFit Face => _face;

    /// <summary>Gets the original experiment. Its support has only the impossible cells of the request.</summary>
    public LogLinearSpec Spec => NominalBasis.Design.Spec;

    /// <summary>Gets the requested controls.</summary>
    public LogLinearOptions Options => _face.Options;

    /// <summary>Gets the proof of which possible cells have a fitted count of zero.</summary>
    public SupportResult.Found Support { get; }

    /// <summary>Gets the design of every active cell, including the forced zeros.</summary>
    /// <remarks>Use <see cref="TableBasis.CreateContrast"/> of this basis to ask <see cref="Estimate"/> about any active cell.</remarks>
    public TableBasis NominalBasis { get; }

    /// <summary>Gets the design of the cells with positive fitted counts, with its own rank and aliases.</summary>
    /// <remarks>
    /// The specification of this design marks the forced zeros as impossible, together with the cells that really are. Read the
    /// original support from <see cref="Spec"/>.
    /// </remarks>
    public TableBasis FaceBasis => _face.Basis;

    /// <summary>Gets the number of active cells less the rank of their design.</summary>
    public int NominalDegreesOfFreedom => Spec.Sample.ActiveCells.Length - NominalBasis.ColumnRank.Rank;

    /// <summary>Gets the number of cells with positive fitted counts less the rank of their design.</summary>
    public int FaceDegreesOfFreedom => _face.DegreesOfFreedom;

    /// <summary>Gets the residual deviance. A forced zero adds nothing to it.</summary>
    public double Deviance => _face.Deviance;

    /// <summary>Gets the sum of squared Pearson residuals over the cells with positive fitted counts.</summary>
    /// <remarks>As a fitted count goes to zero in a cell with no observations, its contribution also goes to zero.</remarks>
    public double Pearson => _face.Pearson;

    /// <summary>Gets the limit of the log likelihood, with the normalizing constants of the sampling plan.</summary>
    public double LogLikelihood => _face.LogLikelihood;

    /// <summary>Gets the fitted counts in full table order. They are zero in forced zeros and outside active cells.</summary>
    public ReadOnlySpan<double> FittedCounts => _face.FittedCounts;

    /// <summary>Gets Pearson residuals in full order, undefined (NaN) where the fitted count is zero.</summary>
    public ReadOnlySpan<double> PearsonResiduals => _face.PearsonResiduals;

    /// <summary>Gets signed deviance residuals in full order, undefined (NaN) where the fitted count is zero.</summary>
    public ReadOnlySpan<double> DevianceResiduals => _face.DevianceResiduals;

    /// <summary>Gets the largest absolute fitted minus observed margin difference, including the grand total.</summary>
    public double MaximumMarginError => _face.MaximumMarginError;

    /// <summary>Gets the largest absolute margin difference divided by the larger of one and its observed total.</summary>
    public double MaximumScaledMarginError => _face.MaximumScaledMarginError;

    /// <summary>Gets the recorded solver status, stopping rule and iterations of the fit to the other cells.</summary>
    public FitRecord Record => _face.Record;

    /// <summary>Gets the estimated size of the buffers for both designs and the fit, in bytes.</summary>
    /// <remarks>The search for forced zeros ends before these buffers exist. It has its own estimate.</remarks>
    public long EstimatedWorkspaceBytes => _face.EstimatedWorkspaceBytes;

    /// <summary>Evaluates linear functions of the coefficients, and shows which of them have a finite value.</summary>
    /// <param name="contrast">A contrast on the schema of <see cref="TableBasis.ColumnRank"/>, from
    /// <see cref="NominalBasis"/> or <see cref="FaceBasis"/>. Both have the same columns in the same order.</param>
    /// <returns>One estimate for each row of the contrast.</returns>
    /// <remarks>
    /// The rank tolerance of the fit decides whether the cells determine a function. The values do not include an offset.
    /// </remarks>
    /// <exception cref="ArgumentException">The contrast has another schema.</exception>
    /// <exception cref="OverflowException">A value is outside the range of a double.</exception>
    public IReadOnlyList<BoundaryEstimate> Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        var (nominal, face) = (NominalBasis.ColumnRank, FaceBasis.ColumnRank);
        if (contrast.Schema != nominal.Schema && contrast.Schema != face.Schema)
        {
            throw new ArgumentException(
                "Use the schema of ColumnRank from NominalBasis or FaceBasis of this fit.", nameof(contrast));
        }

        var coefficients = _face.Poisson.Coefficients.AsReadOnlySpan();
        var weights = new double[coefficients.Length];
        var estimates = new BoundaryEstimate[contrast.RowCount];
        for (var i = 0; i < estimates.Length; i++)
        {
            var row = FaceBasis.Rebind(NominalBasis, contrast, i);
            if (!face.IsEstimable(row))
            {
                var status = nominal.IsEstimable(NominalBasis.Rebind(FaceBasis, contrast, i))
                    ? BoundaryEstimateStatus.Divergent : BoundaryEstimateStatus.NotEstimable;
                estimates[i] = new BoundaryEstimate(status, null);
                continue;
            }

            // Every solution gives the same value. Take the one in which the repeated columns have a coefficient of zero.
            var fitted = face.FittedRow(row, 0);
            for (var j = 0; j < weights.Length; j++)
                weights[j] = fitted[FaceBasis.BasisToCandidate[j]];
            var value = PinnedPrimitives.Dot<double>(weights, coefficients);
            if (!double.IsFinite(value))
                throw new OverflowException($"Estimate {i} is outside the range of a double.");
            estimates[i] = new BoundaryEstimate(BoundaryEstimateStatus.Finite, value);
        }

        return Array.AsReadOnly(estimates);
    }

    /// <summary>Normalizes across the specified table axis in full cell order. A profile with no positive fitted count gives NaN.
    /// </summary>
    /// <remarks>Use the axis object from the fitted table. This operation does not change the sampling plan.</remarks>
    public double[] ConditionalProbabilities(TableAxis axis) => _face.ConditionalProbabilities(axis);

    /// <summary>Gets the probability of one event key in the order of the complementary axes.</summary>
    public double[] ConditionalProbabilities<T>(TableAxis axis, T eventKey) where T : notnull, IEquatable<T> =>
        _face.ConditionalProbabilities(axis, eventKey);
}
