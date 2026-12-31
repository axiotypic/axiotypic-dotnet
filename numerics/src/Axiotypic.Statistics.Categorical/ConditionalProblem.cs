// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Some fixed sums of the counts in a table, and so the set of tables that share them.</summary>
/// <remarks>
/// <para>
/// A log-linear model has unknown parameters. The chance of a table depends on them only through certain totals of the
/// table. Among the tables with the same totals, the chance of each one is then known without any estimate. It is
/// proportional to exp(∑ oᵢnᵢ) / ∏ nᵢ!, where nᵢ is the count in cell i and oᵢ is its offset. This holds for counts with
/// Poisson, multinomial or separate multinomial distributions, if the fixed sums include every total that the design fixed.
/// </para>
/// <para>This describes a problem. <see cref="ExactConditional"/> visits the tables.</para>
/// </remarks>
public sealed class ConditionalProblem
{
    private readonly int _size;
    private readonly int[] _cells;
    private readonly TableTerm[]? _terms;
    private readonly MarginProblem? _margins;
    private readonly IntegerStatistics? _statistics;

    private ConditionalProblem(int size, int[] cells, CountTable? observed, Offset? offset)
    {
        _size = size;
        _cells = cells;
        Observed = observed;
        Offset = offset;
    }

    private ConditionalProblem(LogLinearSpec spec)
        : this(spec.Table.Counts.Length, spec.Sample.ActiveCells.ToArray(), spec.Table, spec.Offset)
    {
        Spec = spec;
        _terms = MarginEquations.LargestTerms(spec);
    }

    private ConditionalProblem(MarginProblem margins)
        : this(margins.Support.Length, Possible(margins.Support), null, margins.Offset) => _margins = margins;

    private ConditionalProblem(CountTable table, int[] cells, IntegerStatistics statistics, Offset? offset)
        : this(table.Counts.Length, cells, table, offset) => _statistics = statistics;

    /// <summary>Gets the observed table, or null if only its margins are known.</summary>
    public CountTable? Observed { get; }

    /// <summary>Gets the fixed contributions to the log means in full table order, or null for no offset.</summary>
    public Offset? Offset { get; }

    /// <summary>Gets the model, if the problem came from one.</summary>
    internal LogLinearSpec? Spec { get; }

    /// <summary>Gets the number of cells in the full table, including impossible ones.</summary>
    internal int Size => _size;

    /// <summary>Gets the positions in the full table of the cells that can hold a count.</summary>
    internal ReadOnlySpan<int> Cells => _cells;

    /// <summary>Fixes the totals that determine the fit of a hierarchical log-linear model.</summary>
    /// <param name="spec">The table and the model. The totals that its sampling plan fixes are among those of the model.</param>
    /// <remarks>
    /// Under independence in a two-way table, for example, these are the row and column totals. A test of the tables then asks
    /// how well the model fits.
    /// </remarks>
    public static ConditionalProblem Create(LogLinearSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return new ConditionalProblem(spec);
    }

    /// <summary>Fixes some margins when the table itself is not known.</summary>
    /// <param name="margins">The margins and the possible cells. The totals can contradict each other.</param>
    /// <remarks>There is no observed table to test. <see cref="ExactConditional.Enumerate"/> lists the tables.</remarks>
    public static ConditionalProblem Create(MarginProblem margins)
    {
        ArgumentNullException.ThrowIfNull(margins);
        return new ConditionalProblem(margins);
    }

    /// <summary>Fixes any whole-number sums of the counts at their observed values.</summary>
    /// <param name="table">The observed table.</param>
    /// <param name="statistics">The sums to fix, and nothing else. If a design fixed a total, include it.</param>
    /// <param name="offset">One finite value for each cell of the full table, on the log scale, or null for none.</param>
    /// <remarks>
    /// The sums might not limit every count, and the number of tables is then infinite. The search looks for a proof that it
    /// is finite before it visits any table.
    /// </remarks>
    /// <exception cref="ArgumentException">The statistics are for a table with another number of cells, or an offset is not
    /// finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The offset has the wrong length.</exception>
    public static ConditionalProblem Create(CountTable table, IntegerStatistics statistics, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(statistics);
        if (statistics.CellCount != table.Counts.Length)
        {
            throw new ArgumentException(
                $"The statistics are for {statistics.CellCount} cells. The table has {table.Counts.Length}.", nameof(statistics));
        }

        if (offset is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(offset.Count, table.Counts.Length, nameof(offset));
            for (var i = 0; i < offset.Count; i++)
            {
                if (!double.IsFinite(offset.Values[i]))
                    throw new ArgumentException($"Expected a finite offset at cell {i}.", nameof(offset));
            }
        }

        return new ConditionalProblem(table, Possible(table.Support), statistics, offset);
    }

    /// <summary>Replaces the fixed sums of a problem with an observed table by other ones, for the same cells.</summary>
    internal ConditionalProblem Replace(IntegerStatistics statistics) => new(Observed!, _cells, statistics, Offset);

    /// <summary>Gets the observed count of each cell that can hold one.</summary>
    /// <param name="parameter">The caller's name for this problem.</param>
    /// <exception cref="ArgumentException">There is no observed table.</exception>
    internal long[] ObservedCounts(string parameter)
    {
        if (Observed is null)
            throw new ArgumentException("A test needs an observed table, and this problem has only margins.", parameter);
        return Array.ConvertAll(_cells, cell => Observed.Counts[cell]);
    }

    /// <summary>Gets the offset of each cell that can hold a count, or null if none of them differs from zero.</summary>
    internal double[]? CellOffset()
    {
        if (Offset is null)
            return null;
        var values = Array.ConvertAll(_cells, cell => Offset.Values[cell]);
        return Array.TrueForAll(values, value => value == 0) ? null : values;
    }

    /// <summary>Estimates the bytes of the equations, and of the vectors with one number for each cell or equation.</summary>
    internal long EstimateBytes()
    {
        Int128 cells = _cells.Length, coefficients = 0, equations = 1;
        IEnumerable<long> margins = _terms?.Select(term => term.Axes.Aggregate(1L, (size, axis) => size * axis.LevelCount))
            ?? _margins?.Margins.Select(margin => (long)margin.Counts.Length) ?? [];
        foreach (var totals in margins)
        {
            coefficients += cells;
            equations += Int128.Min(cells, totals);
        }

        if (_statistics is not null)
        {
            coefficients = cells * _statistics.Count;
            equations = _statistics.Count;
        }

        // A coefficient takes 16 bytes. The builder, the problem and the lists by equation hold it, the last with spare room.
        return (long)Int128.Min((64 * coefficients) + (256 * (cells + equations)) + (16 * (Int128)_size), long.MaxValue);
    }

    /// <summary>Gets one equation for each fixed sum.</summary>
    internal FeasibilityProblem CreateEquations(CancellationToken cancellationToken) =>
        _terms is not null ? MarginEquations.FromModel(Spec!, _terms, cancellationToken).Problem
        : _margins is not null ? MarginEquations
            .FromMargins(_margins, _cells, MarginEquations.AxisSets(_margins), cancellationToken).Problem
        : _statistics!.Select(_cells, Observed!.Counts);

    private static int[] Possible(CellMask support) =>
        [.. Enumerable.Range(0, support.Length).Where(cell => support[cell])];
}
