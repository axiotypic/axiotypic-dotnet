// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fixed score columns to add to a table model with <see cref="LogLinear.FitScored"/>.</summary>
/// <remarks>
/// Give one finite score per level, in the axis's declared order. The methods copy the scores. Equal scores tie
/// effects without combining cells. Supply the unordered main effects and any nuisance interactions separately in
/// the <see cref="LogLinearSpec"/>. Use the same axis objects in the terms and the table.
/// </remarks>
public sealed class ScoreTerms
{
    private readonly TableAxis _axis;
    private readonly double[] _scores;
    private readonly int _degree;
    private readonly int _contrasts;
    private readonly TableAxis? _by;
    private readonly double[]? _multipliers;
    private readonly TableAxis? _layer;
    private readonly int[]? _groups;

    private ScoreTerms(TableAxis axis, double[] scores, int degree, TableAxis? by, double[]? multipliers,
        TableAxis? layer = null, int[]? groups = null, int layers = 1)
    {
        _axis = axis;
        _scores = scores;
        _degree = degree;
        _by = by;
        _multipliers = multipliers;
        _layer = layer;
        _groups = groups;
        _contrasts = by is not null && multipliers is null ? by.LevelCount - 1 : 1;
        ColumnCount = checked(degree * _contrasts * layers);
    }

    /// <summary>Gets the number of candidates before checking for aliases on the active cells.</summary>
    public int ColumnCount { get; }

    /// <summary>Multiplies the row and column scores. With both main effects and unit steps the coefficient is the
    /// log odds ratio for adjacent levels.</summary>
    /// <exception cref="ArgumentException">The axes coincide, a score vector is invalid, or a nonzero product
    /// overflows or rounds to zero.</exception>
    public static ScoreTerms LinearByLinear(TableAxis row, ReadOnlySpan<double> rowScores,
        TableAxis column, ReadOnlySpan<double> columnScores)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(column);
        if (column == row)
            throw new ArgumentException("Use two different axes.", nameof(column));
        var x = CheckScores(row, rowScores, nameof(rowScores));
        var y = CheckScores(column, columnScores, nameof(columnScores));
        if (!double.IsFinite(x.Largest * y.Largest) || x.SmallestNonzero * y.SmallestNonzero == 0)
            throw new ArgumentException("Rescale the scores so nonzero products stay finite and nonzero.", nameof(columnScores));

        return new ScoreTerms(row, rowScores.ToArray(), 1, column, columnScores.ToArray());
    }

    /// <summary>Multiplies a score by each contrast of <paramref name="by"/>. Treatment coding sets the reference
    /// slope to zero. Sum coding makes the slopes sum to zero.</summary>
    /// <remarks>Include the main effect of the scored axis to allow a common slope.</remarks>
    /// <exception cref="ArgumentException">The scores are invalid or the second axis has no contrast or repeats the first.</exception>
    public static ScoreTerms SlopesByLevel(TableAxis axis, ReadOnlySpan<double> scores, TableAxis by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return Polynomial(axis, scores, 1, by);
    }

    /// <summary>Uses powers one through <paramref name="degree"/> of a score, optionally multiplied by each
    /// contrast of <paramref name="by"/> as in <see cref="SlopesByLevel"/>.</summary>
    /// <remarks>Within each power the contrasts follow level order. Center or rescale large scores before taking powers.</remarks>
    /// <exception cref="ArgumentException">The scores or second axis are invalid, or a nonzero power overflows
    /// or rounds to zero.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The degree is below one or reaches the number of distinct scores.</exception>
    /// <exception cref="OverflowException">The number of columns exceeds <see cref="int.MaxValue"/>.</exception>
    public static ScoreTerms Polynomial(TableAxis axis, ReadOnlySpan<double> scores, int degree, TableAxis? by = null)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degree);
        if (by == axis || by?.LevelCount == 1)
            throw new ArgumentException("Use another axis with at least two levels.", nameof(by));

        var (smallestNonzero, largest) = CheckScores(axis, scores, nameof(scores));
        if (degree > 1)
        {
            var sorted = scores.ToArray();
            Array.Sort(sorted);
            var distinct = 1;
            for (var i = 1; i < sorted.Length; i++)
            {
                if (sorted[i] != sorted[i - 1])
                    distinct++;
            }

            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(degree, distinct);
            if (!double.IsFinite(Math.Pow(largest, degree)) || Math.Pow(smallestNonzero, degree) == 0)
                throw new ArgumentException("Rescale the scores so nonzero powers stay finite and nonzero.", nameof(scores));
        }

        return new ScoreTerms(axis, scores.ToArray(), degree, by, null);
    }

    /// <summary>Gives each level of another axis its own copy of the columns, in level order.</summary>
    /// <remarks>
    /// To share coefficients across levels, give a group number per level, starting at zero with no gaps. The method
    /// copies the numbers and groups the columns in that order. Empty <paramref name="groups"/> gives one copy per level.
    /// The columns include every group, so omit the common term unless you intend a dependency.
    /// </remarks>
    /// <exception cref="ArgumentException">The terms already have a layer, the axis repeats or the groups are invalid.</exception>
    /// <exception cref="OverflowException">The number of columns exceeds <see cref="int.MaxValue"/>.</exception>
    public static ScoreTerms Layered(ScoreTerms terms, TableAxis layer, ReadOnlySpan<int> groups = default)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(layer);
        if (terms._layer is not null)
            throw new ArgumentException("The terms already have a layer.", nameof(terms));
        if (layer == terms._axis || layer == terms._by)
            throw new ArgumentException("Use a separate axis for layers.", nameof(layer));

        var count = layer.LevelCount;
        if (!groups.IsEmpty)
        {
            if (groups.Length != count)
                throw new ArgumentException("Expected one group per level.", nameof(groups));

            var seen = new bool[count];
            count = 0;
            foreach (var group in groups)
            {
                if ((uint)group >= (uint)seen.Length)
                    throw new ArgumentException("A group number is out of range.", nameof(groups));
                seen[group] = true;
                count = Math.Max(count, group + 1);
            }

            if (seen.AsSpan(0, count).Contains(false))
                throw new ArgumentException("Use consecutive group numbers starting at zero.", nameof(groups));
        }

        return new ScoreTerms(terms._axis, terms._scores, terms._degree, terms._by, terms._multipliers,
            layer, groups.IsEmpty ? null : groups.ToArray(), count);
    }

    private static (double SmallestNonzero, double Largest) CheckScores(TableAxis axis, ReadOnlySpan<double> scores,
        string parameter)
    {
        if (scores.Length != axis.LevelCount)
            throw new ArgumentException("Expected one score per level.", parameter);
        var smallestNonzero = double.PositiveInfinity;
        var largest = 0.0;
        var varies = false;
        foreach (var score in scores)
        {
            if (!double.IsFinite(score))
                throw new ArgumentException("Expected finite scores.", parameter);
            var size = Math.Abs(score);
            if (size > 0)
                smallestNonzero = Math.Min(smallestNonzero, size);
            largest = Math.Max(largest, size);
            varies |= score != scores[0];
        }

        if (!varies)
            throw new ArgumentException("Expected at least two distinct scores.", parameter);
        return (smallestNonzero, largest);
    }

    internal bool UsesOnly(IReadOnlyList<TableAxis> axes) =>
        axes.Contains(_axis) && (_by is null || axes.Contains(_by)) && (_layer is null || axes.Contains(_layer));

    internal static Column[] Bind(TableDesign design, ReadOnlySpan<ScoreTerms> scores, int width)
    {
        var columns = new Column[width];
        var index = 0;
        foreach (var terms in scores)
        {
            terms.Bind(design, columns.AsSpan(index, terms.ColumnCount));
            index += terms.ColumnCount;
        }

        return columns;
    }

    private void Bind(TableDesign design, Span<Column> columns)
    {
        var x = Resolve(_axis);
        var by = Resolve(_by);
        var layer = Resolve(_layer);
        for (var i = 0; i < ColumnCount; i++)
        {
            var level = i % _contrasts;
            if (level >= by.Coding?.ReferenceIndex)
                level++;
            var trend = i / _contrasts;
            columns[i] = new Column(this, x.Stride, by.Stride, layer.Stride, trend % _degree + 1,
                level, by.Coding?.ReferenceIndex is null, trend / _degree);
        }

        (int Stride, TableCoding? Coding) Resolve(TableAxis? axis)
        {
            if (axis is null)
                return default;
            var stride = 1;
            var index = design.Coding.Count - 1;
            while (design.Coding[index].Axis != axis)
                stride *= design.Coding[index--].Axis.LevelCount;
            return (stride, design.Coding[index]);
        }
    }

    internal readonly struct Column(ScoreTerms terms, int stride, int byStride, int layerStride,
        int power, int level, bool sum, int group)
    {
        internal double Evaluate(int cell)
        {
            if (terms._layer is { } layer)
            {
                var index = cell / layerStride % layer.LevelCount;
                if ((terms._groups?[index] ?? index) != group)
                    return 0;
            }

            var x = terms._scores[cell / stride % terms._scores.Length];
            var value = power == 1 ? x : Math.Pow(x, power);
            if (terms._by is not { } by)
                return value;

            var observed = cell / byStride % by.LevelCount;
            if (terms._multipliers is { } multipliers)
                return value * multipliers[observed];
            return observed == level ? value : sum && observed == by.LevelCount - 1 ? -value : 0;
        }
    }
}
