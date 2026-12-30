// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fixed score columns to add to a table model with <see cref="LogLinear.FitScored"/>.</summary>
/// <remarks>
/// Give one finite score per level in declared order. The methods copy the scores and subtract the first
/// score unless requested otherwise. Equal scores tie effects without combining cells. Supply unordered
/// main effects and nuisance interactions in the <see cref="LogLinearSpec"/>. Use the same axis objects
/// in the terms and the table. See chapter 7 of
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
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

    /// <summary>Multiplies a row score by a column score to give one association column.</summary>
    /// <remarks>With both main effects, a unit step on each axis has log odds ratio equal to the coefficient.</remarks>
    /// <exception cref="ArgumentException">The axes coincide, a score vector has the wrong length or no variation,
    /// centering ties distinct scores, or a score, difference or product is outside the finite range.</exception>
    public static ScoreTerms LinearByLinear(TableAxis row, ReadOnlySpan<double> rowScores, TableAxis column,
        ReadOnlySpan<double> columnScores) =>
        LinearByLinear(row, rowScores, column, columnScores, center: true);

    /// <summary>Multiplies the scores, optionally keeping their supplied origins.</summary>
    /// <remarks>
    /// Set <paramref name="center"/> to false for coefficients and restrictions on the supplied scale. If both main
    /// effects are free, the solver can still shift the origins internally without changing the model. When either
    /// main effect is absent, moving the origins can change the model.
    /// </remarks>
    /// <exception cref="ArgumentException">The axes coincide, the scores are invalid or the product is out of range.</exception>
    public static ScoreTerms LinearByLinear(TableAxis row, ReadOnlySpan<double> rowScores, TableAxis column,
        ReadOnlySpan<double> columnScores, bool center)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(column);
        if (row == column)
            throw new ArgumentException("Use different axes for the two scores.", nameof(column));

        var x = CopyScores(row, rowScores, nameof(rowScores), center);
        var y = CopyScores(column, columnScores, nameof(columnScores), center);
        var (smallX, largeX) = Range(x);
        var (smallY, largeY) = Range(y);
        CheckRange(smallX * smallY, largeX * largeY, nameof(columnScores));
        return new ScoreTerms(row, x, 1, column, y);
    }

    /// <summary>Forms the powers of a score from one through the given degree, in that order.</summary>
    /// <remarks>Omit the categorical main effect of the scored axis to replace it by a trend.</remarks>
    /// <exception cref="ArgumentException">The scores have the wrong length or no variation, centering ties distinct
    /// scores, or a score, difference or power is outside the finite range.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The degree is below one or reaches the number of distinct scores.</exception>
    public static ScoreTerms Polynomial(TableAxis axis, ReadOnlySpan<double> scores, int degree)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new ScoreTerms(axis, Trend(axis, scores, degree), degree, null, null);
    }

    /// <summary>Multiplies each power of a score by the contrasts of another axis, with contrasts varying fastest.</summary>
    /// <remarks>
    /// Treatment coding sets the slope at the reference level to zero. Sum coding makes the slopes sum to zero.
    /// Include a common <see cref="Polynomial"/> as well if the main trend is not already in the model.
    /// </remarks>
    /// <exception cref="ArgumentException">The other axis is the same or has only one level, or the scores are
    /// invalid for <see cref="Polynomial"/>.</exception>
    /// <exception cref="OverflowException">The number of columns exceeds the range of an integer.</exception>
    public static ScoreTerms SlopesByLevel(TableAxis axis, ReadOnlySpan<double> scores, TableAxis by, int degree = 1)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(by);
        if (axis == by || by.LevelCount < 2)
            throw new ArgumentException("Choose another axis with at least two levels.", nameof(by));

        return new ScoreTerms(axis, Trend(axis, scores, degree), degree, by, null);
    }

    /// <summary>Gives each level of another axis its own copy of the columns, in level order.</summary>
    /// <exception cref="ArgumentException">The terms already have a layer or repeat the axis.</exception>
    /// <exception cref="OverflowException">The number of columns exceeds <see cref="int.MaxValue"/>.</exception>
    public static ScoreTerms Layered(ScoreTerms terms, TableAxis layer) => Layered(terms, layer, []);

    /// <summary>Assigns a shared copy of the columns to each group of layers.</summary>
    /// <remarks>
    /// To share coefficients across levels, give a group number per level, starting at zero with no gaps. The method
    /// copies the numbers and groups the columns in that order. Empty <paramref name="groups"/> gives one copy per level.
    /// The columns include every group, so omit the common term unless you intend a dependency.
    /// </remarks>
    /// <exception cref="ArgumentException">The terms already have a layer, the axis repeats or the groups are invalid.</exception>
    /// <exception cref="OverflowException">The number of columns exceeds <see cref="int.MaxValue"/>.</exception>
    public static ScoreTerms Layered(ScoreTerms terms, TableAxis layer, ReadOnlySpan<int> groups)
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

    private static double[] Trend(TableAxis axis, ReadOnlySpan<double> scores, int degree)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degree);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(degree, axis.LevelCount);
        var x = CopyScores(axis, scores, nameof(scores), center: true);
        if (degree > 1)
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(degree, x.Distinct().Count());
        var (small, large) = Range(x);
        CheckRange(Math.Pow(small, degree), Math.Pow(large, degree), nameof(scores));
        return x;
    }

    private static double[] CopyScores(TableAxis axis, ReadOnlySpan<double> scores, string parameter, bool center)
    {
        if (scores.Length != axis.LevelCount)
            throw new ArgumentException("Supply one score per level.", parameter);

        var first = center ? scores[0] : 0;
        var values = new double[scores.Length];
        if (first != 0 && scores.Length > 2)
        {
            // Subtraction preserves order, so any new tie occurs between adjacent scores in sorted order.
            // Reuse the copy for the centered scores in the original level order below.
            scores.CopyTo(values);
            Array.Sort(values);
            for (var i = 1; i < values.Length; i++)
            {
                if (values[i] != values[i - 1] && values[i] - first == values[i - 1] - first)
                    throw new ArgumentException("Rescale the scores to keep distinct values separate after centering.", parameter);
            }
        }

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = scores[i] - first;
            if (!double.IsFinite(values[i]))
                throw new ArgumentException("Scores and their differences must be finite.", parameter);
        }

        if (!values.AsSpan().ContainsAnyExcept(values[0]))
            throw new ArgumentException("Supply at least two distinct scores.", parameter);
        return values;
    }

    // Check the whole declared grid without forming a product for each cell or a column for each power.
    private static (double Small, double Large) Range(double[] values)
    {
        double small = double.PositiveInfinity, large = 0;
        foreach (var value in values)
        {
            if (value != 0)
                small = Math.Min(small, Math.Abs(value));
            large = Math.Max(large, Math.Abs(value));
        }

        return (small, large);
    }

    private static void CheckRange(double small, double large, string parameter)
    {
        if (small == 0 || !double.IsFinite(large))
            throw new ArgumentException("Rescale the scores to avoid underflow or overflow.", parameter);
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
        var center = _multipliers is not null && Covered(_axis) && Covered(_by!)
            ? Centering.Create(this, x.Coding!, by.Coding!, layer.Coding) : null;
        for (var i = 0; i < ColumnCount; i++)
        {
            var level = i % _contrasts;
            if (level >= by.Coding?.ReferenceIndex)
                level++;
            var trend = i / _contrasts;
            columns[i] = new Column(this, x.Stride, by.Stride, layer.Stride, trend % _degree + 1,
                level, by.Coding?.ReferenceIndex is null, trend / _degree, center);
        }

        // With layers, the main effects must also be free to vary by layer.
        bool Covered(TableAxis axis) => design.Spec.Terms.Any(term => term.Axes.Count == (_layer is null ? 1 : 2)
            && term.Axes.Contains(axis) && (_layer is null || term.Axes.Contains(_layer)));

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
        int power, int level, bool sum, int group, Centering? center)
    {
        internal bool Centered => center is not null;
        internal bool Unresolved => center?.Unresolved == true;

        internal double Transform(TableDesign design, ReadOnlySpan<double> row, int column) =>
            center is null ? row[column] : center.Transform(design, row, column, group);

        internal DoubleDouble Evaluate(int cell, bool centered = false)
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
            {
                var y = multipliers[observed];
                return centered && center is not null
                    ? (value - center.X) * (y - center.Y)
                    : (DoubleDouble)value * y;
            }

            return observed == level ? value : sum && observed == by.LevelCount - 1 ? -value : 0;
        }
    }

    // xy = (x − X)(y − Y) + xY + yX − XY. Remove the last three terms before
    // multiplying. They belong to the categorical part of the design.
    internal sealed class Centering
    {
        private readonly ScoreTerms _terms;
        private readonly DoubleDouble _xBase;
        private readonly DoubleDouble _yBase;
        private readonly TableCoding? _layer;

        private Centering(ScoreTerms terms, double x, double y, TableCoding row, TableCoding column, TableCoding? layer)
        {
            _terms = terms;
            X = x;
            Y = y;
            _xBase = Baseline(terms._scores, row);
            _yBase = Baseline(terms._multipliers!, column);
            _layer = layer;
            // Products can be representable even when the product of the two steps is not.
            Unresolved = SmallestStep(terms._scores, x) * SmallestStep(terms._multipliers!, y) == 0;

            static double SmallestStep(double[] scores, double origin)
            {
                var smallest = double.PositiveInfinity;
                foreach (var score in scores)
                {
                    if (score != origin)
                        smallest = Math.Min(smallest, Math.Abs(score - origin));
                }
                return smallest;
            }
        }

        internal bool Unresolved { get; }
        internal DoubleDouble X { get; }
        internal DoubleDouble Y { get; }

        internal static Centering? Create(ScoreTerms terms, TableCoding row, TableCoding column, TableCoding? layer)
        {
            // The nearest point to zero keeps each difference within the original range of magnitudes.
            var x = Origin(terms._scores);
            var y = Origin(terms._multipliers!);
            return x == 0 && y == 0 ? null : new Centering(terms, x, y, row, column, layer);

            static double Origin(double[] scores) => Math.Clamp(0, scores.Min(), scores.Max());
        }

        internal double Transform(TableDesign design, ReadOnlySpan<double> row, int column, int group)
        {
            DoubleDouble value = row[column];
            var intercept = (_xBase * Y) + ((_yBase - Y) * X);
            var share = LayerShare();
            for (var j = 0; j < design.Columns.Count; j++)
            {
                if (row[j] == 0)
                    continue;

                var recipe = design.Columns[j];
                var axes = recipe.Term.Axes;
                if (axes.Count > 2 || (axes.Count == 2 && (_layer is null || !axes.Contains(_layer.Axis))))
                    continue;

                var effect = intercept;
                var multiplier = share;
                for (var k = 0; k < axes.Count; k++)
                {
                    var axis = axes[k];
                    var index = recipe.LevelIndices[k];
                    if (axis == _terms._layer)
                        multiplier = Indicator(index) - share;
                    else if (axis == _terms._axis)
                        effect = (_terms._scores[index] - _xBase) * Y;
                    else if (axis == _terms._by)
                        effect = (_terms._multipliers![index] - _yBase) * X;
                    else
                        effect = 0;
                }

                value -= row[j] * effect * multiplier;
            }

            return value.High;

            int Indicator(int index) => (_terms._groups?[index] ?? index) == group ? 1 : 0;

            DoubleDouble LayerShare()
            {
                if (_layer is null)
                    return 1;
                if (_layer.ReferenceIndex is int reference)
                    return Indicator(reference);
                var count = _layer.Axis.LevelCount;
                return (DoubleDouble)Enumerable.Range(0, count).Sum(Indicator) / count;
            }
        }

        private static DoubleDouble Baseline(double[] scores, TableCoding coding)
        {
            if (coding.ReferenceIndex is int reference)
                return scores[reference];

            DoubleDouble mean = 0;
            foreach (var score in scores)
                mean += (DoubleDouble)score / scores.Length;
            return mean;
        }
    }
}
