// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A log-linear design X and the totals Xᵀn, without the individual counts n.</summary>
public sealed class SufficientStatistics
{
    private readonly double[] _targets;
    private readonly double[] _initialCounts;

    private SufficientStatistics(DesignMatrix design, ReadOnlySpan<double> targets, Offset? offset,
        ReadOnlySpan<double> initialCounts, MatrixIpfMethod method)
    {
        Design = design;
        _targets = targets.ToArray();
        Offset = offset;
        _initialCounts = initialCounts.ToArray();
        Method = method;
    }

    /// <summary>Gets the design, with one row for each possible cell.</summary>
    public DesignMatrix Design { get; }

    /// <summary>Gets the supplied totals, one per column in design order.</summary>
    public ReadOnlySpan<double> Targets => _targets;

    /// <summary>Gets the known contributions to the log means, or null for all zeros.</summary>
    public Offset? Offset { get; }

    /// <summary>Gets the starting counts, or an empty span to use the offset. The fit can subtract a linear combination
    /// of design columns from a large offset to preserve small updates.</summary>
    public ReadOnlySpan<double> InitialCounts => _initialCounts;

    internal MatrixIpfMethod Method { get; }

    /// <summary>Retains the immutable design and offset and copies the totals and any starting counts.</summary>
    /// <param name="design">The design, including any intercept. Omit impossible cells.</param>
    /// <param name="targets">The product of the transpose of the design with the counts. A signed column can have a negative
    /// or zero total.</param>
    /// <param name="offset">One known contribution per row, on the log scale.</param>
    /// <param name="initialCounts">Optional positive counts in row order. The fit checks that their logs less the offset
    /// belong to the column space of the design.</param>
    /// <returns>The input to <see cref="MatrixIpf"/>.</returns>
    /// <exception cref="ArgumentException">The design is empty, a length is wrong, a value is missing or nonfinite, or a
    /// starting count is not positive.</exception>
    public static SufficientStatistics Create(DesignMatrix design, ReadOnlySpan<double> targets, Offset? offset = null,
        ReadOnlySpan<double> initialCounts = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.RowCount == 0 || design.ColumnCount == 0)
            throw new ArgumentException("Expected at least one row and one column.", nameof(design));
        if (targets.Length != design.ColumnCount)
            throw new ArgumentException("Expected one total per column.", nameof(targets));
        if (offset is not null && offset.Count != design.RowCount)
            throw new ArgumentException("Expected one offset per row.", nameof(offset));
        if (!initialCounts.IsEmpty && initialCounts.Length != design.RowCount)
            throw new ArgumentException("Expected one starting count per row.", nameof(initialCounts));

        foreach (var target in targets)
        {
            if (!double.IsFinite(target))
                throw new ArgumentException("Expected finite totals.", nameof(targets));
        }

        var method = MatrixIpfMethod.IndicatorUpdates;
        for (var row = 0; row < design.RowCount; row++)
        {
            foreach (var value in design.RowSpan(row))
            {
                if (!double.IsFinite(value))
                    throw new ArgumentException($"Expected finite predictors at row {row}.", nameof(design));
                if (value is not (0 or 1))
                    method = MatrixIpfMethod.CoordinateSolve;
            }

            if (offset is not null && !double.IsFinite(offset.Values[row]))
                throw new ArgumentException($"Expected a finite offset at row {row}.", nameof(offset));
            if (!initialCounts.IsEmpty && !(initialCounts[row] > 0 && double.IsFinite(initialCounts[row])))
                throw new ArgumentException($"Expected a positive finite starting count at row {row}.", nameof(initialCounts));
        }

        return new SufficientStatistics(design, targets, offset, initialCounts, method);
    }
}
