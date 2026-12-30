// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fixed quantitative effects to add to a log-linear table model.</summary>
/// <remarks>
/// Supply one finite score per level, in the order of the keys on the original table axis. Each method copies the
/// scores and subtracts the first score before forming powers or products. Ties leave the levels and their counts
/// separate. If subtraction rounds distinct scores to the same value, the method rejects the scores.
/// Specify unordered main effects and fixed totals in <see cref="LogLinearSpec"/>.
/// See chapter 7 of <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
/// </remarks>
public sealed class ScoreTerms
{
    private readonly TableAxis _axis;
    private readonly double[] _scores;
    private readonly TableAxis? _other;
    private readonly double[]? _otherScores;
    private readonly int _degree;
    private readonly TableAxis? _layer;

    private ScoreTerms(TableAxis axis, double[] scores, int degree, TableAxis? other = null,
        double[]? otherScores = null, TableAxis? layer = null)
    {
        _axis = axis;
        _scores = scores;
        _other = other;
        _otherScores = otherScores;
        _degree = degree;
        _layer = layer;
        var contrasts = other is not null && otherScores is null ? other.LevelCount - 1 : 1;
        ColumnCount = checked(degree * contrasts * (layer?.LevelCount ?? 1));
    }

    /// <summary>Gets the number of columns before checking for aliases on the active cells.</summary>
    public int ColumnCount { get; }

    /// <summary>Multiplies a row score by a column score to give one association column.</summary>
    /// <remarks>With both main effects, a unit step on each axis has log odds ratio equal to the coefficient.</remarks>
    /// <exception cref="ArgumentException">The axes coincide, a score vector has the wrong length or no variation,
    /// centering ties distinct scores, or a score, difference or product is outside the finite range.</exception>
    public static ScoreTerms LinearByLinear(TableAxis row, ReadOnlySpan<double> rowScores, TableAxis column,
        ReadOnlySpan<double> columnScores)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(column);
        if (row == column)
            throw new ArgumentException("Use different axes for the two scores.", nameof(column));

        var x = Center(row, rowScores, nameof(rowScores));
        var y = Center(column, columnScores, nameof(columnScores));
        var (smallX, largeX) = Range(x);
        var (smallY, largeY) = Range(y);
        CheckRange(smallX * smallY, largeX * largeY, nameof(columnScores));
        return new ScoreTerms(row, x, 1, column, y);
    }

    /// <summary>Forms the powers of a score from one through the given degree, in that order.</summary>
    /// <remarks>Omit the categorical main effect of the scored axis to replace it by a trend.</remarks>
    /// <exception cref="ArgumentException">The scores have the wrong length or no variation, centering ties distinct
    /// scores, or a score, difference or power is outside the finite range.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The degree is below one or reaches the number of levels.</exception>
    public static ScoreTerms Polynomial(TableAxis axis, ReadOnlySpan<double> scores, int degree)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return new ScoreTerms(axis, Trend(axis, scores, degree), degree);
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

        return new ScoreTerms(axis, Trend(axis, scores, degree), degree, by);
    }

    /// <summary>Gives each level of a third factor its own copy of the columns, in layer order.</summary>
    /// <remarks>Each copy is zero outside its layer. Fit the original terms instead for a common effect.</remarks>
    /// <exception cref="ArgumentException">The terms already have a layer, or the layer is an axis in the terms.</exception>
    /// <exception cref="OverflowException">The number of columns exceeds the range of an integer.</exception>
    public static ScoreTerms Layered(ScoreTerms terms, TableAxis layer)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(layer);
        if (terms._layer is not null || layer == terms._axis || layer == terms._other)
            throw new ArgumentException("Use a single layer axis distinct from the axes of the terms.", nameof(layer));

        return new ScoreTerms(terms._axis, terms._scores, terms._degree, terms._other, terms._otherScores, layer);
    }

    private static double[] Trend(TableAxis axis, ReadOnlySpan<double> scores, int degree)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degree);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(degree, axis.LevelCount);
        var x = Center(axis, scores, nameof(scores));
        var (small, large) = Range(x);
        CheckRange(Math.Pow(small, degree), Math.Pow(large, degree), nameof(scores));
        return x;
    }

    private static double[] Center(TableAxis axis, ReadOnlySpan<double> scores, string parameter)
    {
        if (scores.Length != axis.LevelCount)
            throw new ArgumentException("Supply one score per level.", parameter);

        var first = scores[0];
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

        if (!values.AsSpan().ContainsAnyExcept(0.0))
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

    internal void Bind(TableDesign design, Span<Func<int, double>> columns, string parameter)
    {
        var xStride = Stride(_axis, out _);
        var yStride = Stride(_other, out var coding);
        var layerStride = Stride(_layer, out _);
        var width = _otherScores is null && _other is not null ? _other.LevelCount - 1 : 1;
        var index = 0;
        for (var layer = 0; layer < (_layer?.LevelCount ?? 1); layer++)
        {
            for (var power = 1; power <= _degree; power++)
            {
                for (var j = 0; j < width; j++)
                    columns[index++] = Column(layer, power, j >= coding?.ReferenceIndex ? j + 1 : j);
            }
        }

        Func<int, double> Column(int layer, int power, int selected) => cell =>
        {
            if (_layer is not null && cell / layerStride % _layer.LevelCount != layer)
                return 0;

            var x = _scores[cell / xStride % _scores.Length];
            var value = power == 1 ? x : Math.Pow(x, power);
            if (_other is null)
                return value;

            var level = cell / yStride % _other.LevelCount;
            if (_otherScores is not null)
                return value * _otherScores[level];
            if (level == selected)
                return value;
            return coding!.ReferenceIndex is null && level == _other.LevelCount - 1 ? -value : 0;
        };

        int Stride(TableAxis? axis, out TableCoding? choice)
        {
            choice = null;
            if (axis is null)
                return 1;
            var stride = 1;
            for (var i = design.Coding.Count - 1; i >= 0; i--)
            {
                if (design.Coding[i].Axis == axis)
                {
                    choice = design.Coding[i];
                    return stride;
                }

                stride *= design.Coding[i].Axis.LevelCount;
            }

            throw new ArgumentException("Use the original table axes for score terms.", parameter);
        }
    }
}
