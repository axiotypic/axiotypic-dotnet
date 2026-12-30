// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A log-linear design X, the observed products Xᵀn and a log offset in row order.</summary>
public sealed class SufficientStatistics
{
    private readonly double[] _targets;

    private SufficientStatistics(DesignMatrix design, double[] targets, Offset? offset) =>
        (Design, _targets, Offset) = (design, targets, offset);

    /// <summary>Gets the immutable design, with one row per possible cell.</summary>
    public DesignMatrix Design { get; }

    /// <summary>Gets one observed total per column, including dependent columns.</summary>
    public ReadOnlySpan<double> Targets => _targets;

    /// <summary>Gets the log offset, or null for a zero offset.</summary>
    public Offset? Offset { get; }

    /// <summary>Retains the design and offset and copies the totals.</summary>
    /// <exception cref="ArgumentException">The inputs are incomplete, nonfinite or have incompatible dimensions.</exception>
    public static SufficientStatistics Create(DesignMatrix design, ReadOnlySpan<double> targets, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.Missing.Count > 0 || design.RowCount == 0 || design.ColumnCount == 0)
            throw new ArgumentException("Expected a complete, nonempty design.", nameof(design));
        if (targets.Length != design.ColumnCount)
            throw new ArgumentException("Expected one total per column.", nameof(targets));
        foreach (var target in targets)
        {
            if (!double.IsFinite(target))
                throw new ArgumentException("Expected finite totals.", nameof(targets));
        }

        if (offset is not null && offset.Count != design.RowCount)
            throw new ArgumentException("Expected one offset per row.", nameof(offset));
        for (var i = 0; i < design.RowCount; i++)
        {
            if (!double.IsFinite(offset?.Values[i] ?? 0))
                throw new ArgumentException("Expected finite offsets.", nameof(offset));
            foreach (var value in design.RowSpan(i))
            {
                if (!double.IsFinite(value))
                    throw new ArgumentException("Expected finite entries.", nameof(design));
            }
        }

        return new SufficientStatistics(design, targets.ToArray(), offset);
    }
}
