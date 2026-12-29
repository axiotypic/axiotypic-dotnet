// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A log-linear model fitted by weighted least squares to the logs of counts.</summary>
/// <remarks>
/// <para>
/// The rows are the active cells of the table in the order of <see cref="TableDesign.RowToCell"/>. The response is the log of
/// a count, and its weight is the same count.
/// </para>
/// <para>
/// The model keeps the columns that the sampling plan forces into it, and the covariance leaves out the variance of each
/// fixed total. But least squares does not reproduce the margins. The sum of <see cref="FittedCounts"/> can differ from a
/// fixed total, which a fit by <see cref="LogLinear"/> would match.
/// </para>
/// </remarks>
public sealed class TableWlsFit : CategoricalWlsFit
{
    private readonly double[] _means;

    internal TableWlsFit(TableBasis basis, WlsRows rows, TableFit? larger, string parameter, CancellationToken cancellationToken)
        : base(basis.ColumnRank, basis.Matrix, [.. Enumerable.Range(0, basis.ColumnRank.Rank)], rows, basis.Design.Spec.Sample,
            parameter, cancellationToken)
    {
        (Basis, Larger) = (basis, larger);
        ParameterCount = Rank;
        foreach (var total in Spec.Sample.FixedTotals)
        {
            if (total > 0)
                ParameterCount--;
        }

        _means = new double[Spec.Table.Counts.Length];
        for (var row = 0; row < FittedValues.Length; row++)
        {
            var mean = Math.Exp(FittedValues[row]);
            if (!double.IsFinite(mean))
                throw new OverflowException("A fitted count is outside the range of a double.");
            _means[basis.Design.RowToCell[row]] = mean;
        }
    }

    /// <summary>Gets the experiment, with its axes, support, offsets and fixed totals.</summary>
    public LogLinearSpec Spec => Basis.Design.Spec;

    /// <summary>Gets the recipes, the independent design and its aliases. <see cref="TableBasis.Contrast"/> states a question
    /// about cells for <see cref="CategoricalWlsFit.Estimate"/>.</summary>
    public TableBasis Basis { get; }

    /// <summary>Gets the larger model that supplied the counts, or null if they are the observed ones.</summary>
    public TableFit? Larger { get; }

    /// <summary>Gets the rank less the number of positive fixed totals.</summary>
    public int ParameterCount { get; }

    /// <summary>Gets the exponentials of the fitted values in full table order, zero outside active cells.</summary>
    public ReadOnlySpan<double> FittedCounts => _means;
}
